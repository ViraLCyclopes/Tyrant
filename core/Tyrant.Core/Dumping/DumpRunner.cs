using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Core.Jobs;
using Tyrant.Core.Workspaces;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Dumping;

public interface IGameLauncher
{
    /// <summary>True when the game is already running (Steam would not start a second copy, so no dump could arrive).</summary>
    bool IsRunning(GameInstall install);

    void Launch(GameInstall install);
}

/// <summary>Starts the game through Steam (so Steam DRM and overlays behave normally).</summary>
public sealed class SteamLauncher : IGameLauncher
{
    public bool IsRunning(GameInstall install)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameInstall.ExeName));
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    public void Launch(GameInstall install)
    {
        if (install.SteamAppId is null)
            throw new TyrantException(TyrantErrorCode.DumpFailed,
                "The game's Steam app id is unknown (the game folder is not inside a Steam library), so Tyrant cannot start it for the data dump. Run the game from its Steam library folder.");
        try
        {
            Process.Start(new ProcessStartInfo($"steam://rungameid/{install.SteamAppId}") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new TyrantException(TyrantErrorCode.DumpFailed, $"Could not ask Steam to start the game (is Steam installed?): {ex.Message}", FixAction.None, ex);
        }
    }
}

/// <summary>Asks the installed mod for a dump, starts the game and moves the result into &lt;workspace&gt;/data.</summary>
public sealed partial class DumpRunner(IGameLauncher launcher, int moveAttempts = 50)
{
    public const string OutputName = "data";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Long, because the first start after a game update can take minutes; a game that closes or never starts is noticed much sooner.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(15);

    /// <summary>The dumper gives up this long before Tyrant does, so its own reason arrives.</summary>
    private static readonly TimeSpan DumperMargin = TimeSpan.FromSeconds(60);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How long the game may take to appear (Steam may be asking the user something).</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long the running game may take to load MelonLoader, which normally starts its log within seconds.</summary>
    public TimeSpan LoaderTimeout { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>How long the running game may take to load the data dumper, which normally starts seconds after MelonLoader.</summary>
    public TimeSpan DumperTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>How long the game must be gone before its dump is given up on.</summary>
    public TimeSpan ExitGrace { get; init; } = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MoveRetryDelay = TimeSpan.FromMilliseconds(100);

    public static string RequestPath(GameInstall install) => ModLoaderInstaller.RequestPath(install);

    public DumpManifestFile Run(GameInstall install, Workspace ws, TimeSpan timeout, IProgress<JobProgress>? progress, CancellationToken ct)
    {
        if (ModLoaderInstaller.GetState(install) != InstallState.Installed)
            throw new TyrantException(TyrantErrorCode.DumperNotInstalled, "The dumper mod is not installed in the game folder. Install it first (Workspace → Install Tyrant in game, or 'tyrant dump install').",
                FixAction.InstallDumper);

        if (ModLoaderInstaller.NeedsLoader(install))
            throw new TyrantException(TyrantErrorCode.DumperNotInstalled, "MelonLoader is missing from the game folder, so the game would start without Tyrant's data dumper. Install Tyrant in the game again (it brings MelonLoader; your mods stay), then run the data dump.",
                FixAction.InstallDumper);

        if (launcher.IsRunning(install))
            throw new TyrantException(TyrantErrorCode.DumpFailed, "Prehistoric Kingdom is already running; close it first, then run the data dump again (Workspace → Run data dump, or 'tyrant dump run').");

        var requestId = Guid.NewGuid().ToString("N");
        var tmp = Path.Combine(ws.Dir, $"data.tmp-{requestId}");
        var fingerprint = GameFingerprint.Compute(install);
        var requestPath = RequestPath(install);
        var success = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(requestPath)!);
            var expires = DateTime.UtcNow.Add(timeout);
            File.WriteAllText(requestPath, JsonSerializer.Serialize(new
            {
                requestId,
                outputDir = tmp,
                buildGuid = fingerprint.BuildGuid,
                timeoutSeconds = (float)Math.Max(60, (timeout - DumperMargin).TotalSeconds),
                // The mod ignores a request older than this, so one left behind (crash, power loss) never fires a surprise dump.
                expiresUtc = expires.ToString("o"),
                settleSeconds = 5f,
                quitWhenDone = true,
            }, Json));
            DumpMarker.Write(ModLoaderInstaller.RecordDir(install), expires); // the framework applies no mods: the dump lists only the game's own

            progress?.Report(new JobProgress(0, "Starting the game"));
            var launchedUtc = DateTime.UtcNow;
            launcher.Launch(install);

            var manifestPath = Path.Combine(tmp, "manifest.json");
            var stopwatch = Stopwatch.StartNew();
            DumpManifestFile? manifest;
            TimeSpan? seen = null; // when the game was first running since the launch
            TimeSpan? goneSince = null;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var running = launcher.IsRunning(install); // before the manifest: a game that closes writes it first
                if (running) seen ??= stopwatch.Elapsed;
                var log = LogIsFrom(install, launchedUtc) ? LogLines(install) : null;
                manifest = DumpManifestFile.TryRead(manifestPath);
                if (manifest is not null && manifest.RequestId == requestId) break;
                if (running)
                {
                    goneSince = null;
                    if (stopwatch.Elapsed - seen > DumperTimeout && log is not null && log[0] != UnreadableLog && !log.Any(IsDumpRequested))
                        throw new TyrantException(TyrantErrorCode.DumpFailed, "The game is running, but no data dump will come: " + WhyNoDumper(log) + " You can close the game." + LogEnd(log));
                    if (stopwatch.Elapsed - seen > LoaderTimeout && log is null)
                        throw new TyrantException(TyrantErrorCode.DumpFailed, "The game is running, but no data dump will come: " + WhatTheLogSays(install, launchedUtc) + " You can close the game.");
                }
                else if (seen is not null)
                {
                    goneSince ??= stopwatch.Elapsed;
                    if (stopwatch.Elapsed - goneSince >= ExitGrace)
                        throw new TyrantException(TyrantErrorCode.DumpFailed, "The game closed before the data dump was written. " + WhatTheLogSays(install, launchedUtc));
                }
                else if (stopwatch.Elapsed > StartTimeout && log is null)
                    throw new TyrantException(TyrantErrorCode.DumpTimeout,
                        $"The game did not start within {StartTimeout.TotalSeconds:0} s. Open Steam, answer anything it asks about the game (an update, a cloud save conflict), then run the data dump again.");
                if (stopwatch.Elapsed > timeout)
                    throw new TyrantException(TyrantErrorCode.DumpTimeout, $"No dump arrived within {timeout.TotalSeconds:0} s. " + WhatTheLogSays(install, launchedUtc));
                progress?.Report(new JobProgress(Math.Min(0.95, stopwatch.Elapsed / timeout), $"Waiting for {WaitingFor(running, log)} ({stopwatch.Elapsed.TotalSeconds:0} s)"));
                Thread.Sleep(PollInterval);
            }

            if (manifest.Counts.Count == 0)
                throw new TyrantException(TyrantErrorCode.DumpFailed,
                    "The data dump failed in the game: " + string.Join("; ", manifest.Errors.Take(5)));

            var old = ws.DataDir + ".old-" + requestId;
            var hadOld = Directory.Exists(ws.DataDir);
            if (hadOld) MoveWithRetry(ws.DataDir, old, ct);
            try
            {
                MoveWithRetry(tmp, ws.DataDir, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                if (hadOld) MoveWithRetry(old, ws.DataDir, CancellationToken.None); // put the previous dump back
                throw new TyrantException(TyrantErrorCode.DumpFailed,
                    $"The new dump could not be moved into the workspace ({ex.Message}); the previous data was kept. Close anything that has files in the workspace open and run the dump again.", inner: ex);
            }
            if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
            ws.StampOutput(OutputName, fingerprint);
            success = true;
            progress?.Report(new JobProgress(1.0, "Done"));
            return manifest;
        }
        finally
        {
            TryDeleteFile(requestPath);
            TryDeleteFile(Path.Combine(ModLoaderInstaller.RecordDir(install), DumpMarker.FileName));
            if (!success && Directory.Exists(tmp)) TryDeleteDirectory(tmp);
        }
    }

    /// <summary>
    /// Windows refuses to move a folder while any file in it is open (the app may be reading the previous dump), so
    /// retry for a few seconds before giving up rather than throwing away a dump the user waited for.
    /// </summary>
    private void MoveWithRetry(string source, string destination, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(source, destination);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < moveAttempts)
            {
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(MoveRetryDelay);
            }
        }
    }

    /// <summary>MelonLoader starts Latest.log anew with each game start; one written before the launch tells nothing about this start.</summary>
    private static bool LogIsFrom(GameInstall install, DateTime launchedUtc)
    {
        var log = new FileInfo(ModLoaderInstaller.LogPath(install));
        return log.Exists && log.LastWriteTimeUtc >= launchedUtc.AddSeconds(-2);
    }

    private static bool IsDumpRequested(string line) => line.Contains("[Tyrant_Dumper] Dump requested", StringComparison.Ordinal);

    /// <summary>What the dump waits on now, for the progress text: a user's screenshot then shows where it stopped. <paramref name="log"/>: this start's MelonLoader log, null before there is one.</summary>
    public static string WaitingFor(bool running, IReadOnlyList<string>? log) =>
        log is null ? running ? "MelonLoader to start" : "Steam to start the game"
        : log.Any(l => l.Contains("[Tyrant_Dumper] Game databases found", StringComparison.Ordinal)) ? "the data to be written"
        : log.Any(IsDumpRequested) ? "the game to load its data"
        : "MelonLoader to load the mods";

    /// <summary>One line: MelonLoader runs, but the dumper did not load or did not take the request.</summary>
    private static string WhyNoDumper(IReadOnlyList<string> log)
    {
        if (log.LastOrDefault(l => l.Contains("[Tyrant_Dumper]", StringComparison.Ordinal)) is { } said)
            return $"Tyrant's data dumper did not take the request. The game's log says: {said.Trim()}";
        var loader = log.Select(l => LoaderVersion().Match(l)).FirstOrDefault(m => m.Success)?.Value ?? ModLoaderInstaller.LoaderName;
        var error = log.FirstOrDefault(l => l.Contains("Tyrant.Dumper", StringComparison.Ordinal) && (l.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase) || l.Contains("[WARNING]", StringComparison.OrdinalIgnoreCase)));
        return $"{loader} started, but did not load Tyrant's data dumper (Tyrant is made for MelonLoader {ModLoaderInstaller.Version})."
            + (error is null ? "" : $" The game's log says: {error.Trim()}")
            + " Use Workspace → Update Tyrant in game if it is offered; with another MelonLoader version, install that one.";
    }

    [GeneratedRegex(@"MelonLoader v\d+(\.\d+)+")]
    private static partial Regex LoaderVersion();

    private static string LogEnd(IReadOnlyList<string> lines) =>
        $"{Environment.NewLine}Last MelonLoader log lines:{Environment.NewLine}{string.Join(Environment.NewLine, lines.TakeLast(20).Select(l => "  " + l))}";

    /// <summary>The cause first (the status line shows only the start of an error), then the end of the log.</summary>
    private static string WhatTheLogSays(GameInstall install, DateTime launchedUtc)
    {
        if (!LogIsFrom(install, launchedUtc))
            return "MelonLoader did not start with the game: a game update, Steam's file check or an antivirus may have removed it, or the workspace points to another copy of the game than Steam starts. Use Workspace → Update Tyrant in game if it is offered, else Uninstall from game and Install Tyrant in game, then run the data dump again.";
        var lines = LogLines(install);
        var cause = lines.LastOrDefault(l => l.Contains("[ERROR]", StringComparison.OrdinalIgnoreCase)) ?? lines.LastOrDefault(l => l.Contains("[Tyrant_Dumper]", StringComparison.Ordinal));
        return (cause is null ? "The data dumper did not start." : $"The game's log says: {cause.Trim()}") + LogEnd(lines);
    }

    private const string UnreadableLog = "(the MelonLoader log could not be read)";

    private static IReadOnlyList<string> LogLines(GameInstall install)
    {
        var log = ModLoaderInstaller.LogPath(install);
        try
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0).ToList();
            return lines.Count > 0 ? lines : ["(the MelonLoader log is empty)"];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [UnreadableLog];
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { Directory.Delete(path, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
