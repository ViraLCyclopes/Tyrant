using System.Text.Json;
using Tyrant.Core.Dumping;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Core.Workspaces;
using Tyrant.Dumper.Serialization;

namespace Tyrant.Core.Tests;

public class DumpRunnerTests
{
    // Windows wildcards match "data" itself for "data.*", so filter by name explicitly.
    private static IEnumerable<string> LeftoverDumpFolders(Workspace ws) =>
        Directory.GetDirectories(ws.Dir).Select(Path.GetFileName).OfType<string>().Where(n => n.StartsWith("data.", StringComparison.OrdinalIgnoreCase));

    private static string TempDir() => Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"));

    /// <summary>Marks the fake game as having our mod installed.</summary>
    private static GameInstall Installed(FakeGame game)
    {
        var install = new GameInstall(game.Root, null);
        Directory.CreateDirectory(ModLoaderInstaller.RecordDir(install));
        File.WriteAllText(Path.Combine(ModLoaderInstaller.RecordDir(install), "install.json"), """{"installedLoader":true,"files":[],"createdDirs":[]}""");
        File.WriteAllBytes(Path.Combine(game.Root, "version.dll"), FakeGame.MelonLoaderDll());
        Directory.CreateDirectory(Path.Combine(game.Root, "MelonLoader"));
        return install;
    }

    [Fact]
    public void Request_and_log_live_in_melonloader_folders()
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        Assert.Equal(Path.Combine(game.Root, "UserData", "tyrant.dumper.request.json"), DumpRunner.RequestPath(install));
    }

    /// <summary>Simulates the plugin: reads the request and writes a dump with the given number of objects.</summary>
    private sealed class FakePluginLauncher(int objects, Action<string>? beforeWrite = null) : IGameLauncher
    {
        public int Launches { get; private set; }

        public bool IsRunning(GameInstall install) => false;

        public void Launch(GameInstall install)
        {
            Launches++;
            var request = JsonDocument.Parse(File.ReadAllText(DumpRunner.RequestPath(install))).RootElement;
            var output = request.GetProperty("outputDir").GetString()!;
            beforeWrite?.Invoke(output);
            var result = new DumpResult();
            for (var i = 0; i < objects; i++)
                result.Objects.Add(new DumpObject(typeof(object), new EngineObjectInfo("PrehistoricKingdom.AnimalData", $"Animal{i}", i), "{}"));
            DumpWriter.Write(output, result, [], new DumpManifest { RequestId = request.GetProperty("requestId").GetString()!, BuildGuid = "b" });
        }
    }

    private sealed class SilentLauncher : IGameLauncher
    {
        public bool IsRunning(GameInstall install) => false;
        public void Launch(GameInstall install) { }
    }

    private sealed class AlreadyRunningLauncher : IGameLauncher
    {
        public bool Launched { get; private set; }
        public bool IsRunning(GameInstall install) => true;
        public void Launch(GameInstall install) => Launched = true;
    }

    [Fact]
    public void Game_already_running_is_refused_before_writing_a_request()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        var launcher = new AlreadyRunningLauncher();

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(launcher).Run(install, ws, TimeSpan.FromSeconds(1), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        Assert.Contains("already running", ex.Message);
        Assert.False(launcher.Launched);
        Assert.False(File.Exists(DumpRunner.RequestPath(install)));
    }

    [Fact]
    public void Successful_run_swaps_in_the_new_data_and_cleans_up()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        File.WriteAllText(Path.Combine(ws.DataDir, "old.txt"), "previous dump");

        var manifest = new DumpRunner(new FakePluginLauncher(3)) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromSeconds(5), null, CancellationToken.None);

        Assert.Equal(3, manifest.Counts["PrehistoricKingdom.AnimalData"]);
        Assert.True(File.Exists(Path.Combine(ws.DataDir, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(ws.DataDir, "objects", "PrehistoricKingdom.AnimalData", "Animal2.json")));
        Assert.False(File.Exists(Path.Combine(ws.DataDir, "old.txt")));
        Assert.False(File.Exists(DumpRunner.RequestPath(install)));
        Assert.Empty(LeftoverDumpFolders(ws));
        Assert.Contains(DumpRunner.OutputName, Workspace.Open(ws.Dir).Data.Outputs.Keys);
    }

    [Fact]
    public void Timeout_keeps_previous_data_and_reports_the_log_tail()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        File.WriteAllText(Path.Combine(ws.DataDir, "old.txt"), "previous dump");
        Directory.CreateDirectory(Path.Combine(game.Root, "MelonLoader"));
        File.WriteAllText(ModLoaderInstaller.LogPath(install), "line one\n[Error] something broke\n");

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(new SilentLauncher()) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromMilliseconds(200), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumpTimeout, ex.Code);
        Assert.Contains("something broke", ex.Message);
        Assert.True(File.Exists(Path.Combine(ws.DataDir, "old.txt")));
        Assert.False(File.Exists(DumpRunner.RequestPath(install)));
        Assert.Empty(LeftoverDumpFolders(ws));
    }

    [Fact]
    public void Dump_without_objects_is_a_failure()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(new FakePluginLauncher(0)) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromSeconds(5), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
    }

    [Fact]
    public void Manifest_from_another_request_is_ignored()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(new StaleOnlyLauncher()) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromMilliseconds(200), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumpTimeout, ex.Code);
    }

    private sealed class StaleOnlyLauncher : IGameLauncher
    {
        public bool IsRunning(GameInstall install) => false;

        public void Launch(GameInstall install)
        {
            var output = JsonDocument.Parse(File.ReadAllText(DumpRunner.RequestPath(install))).RootElement.GetProperty("outputDir").GetString()!;
            DumpWriter.Write(output, new DumpResult(), [], new DumpManifest { RequestId = "someone-else" });
        }
    }

    [Fact]
    public void Run_without_the_plugin_reports_not_installed()
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var ws = Workspace.Create(TempDir(), install);

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(new SilentLauncher()).Run(install, ws, TimeSpan.FromSeconds(1), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumperNotInstalled, ex.Code);
        Assert.Contains("tyrant dump install", ex.Message);
        Assert.Equal(FixAction.InstallDumper, ex.Fix);
    }

    private sealed class CapturingLauncher : IGameLauncher
    {
        public string? Request { get; private set; }
        public bool IsRunning(GameInstall install) => false;
        public void Launch(GameInstall install) => Request = File.ReadAllText(DumpRunner.RequestPath(install));
    }

    [Fact]
    public void Request_carries_an_expiry_matching_the_timeout()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        var launcher = new CapturingLauncher();
        var started = DateTime.UtcNow;

        Assert.Throws<TyrantException>(() => new DumpRunner(launcher) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromSeconds(1), null, CancellationToken.None));

        var expires = DateTime.Parse(JsonDocument.Parse(launcher.Request!).RootElement.GetProperty("expiresUtc").GetString()!, null,
            System.Globalization.DateTimeStyles.RoundtripKind);
        Assert.InRange(expires, started, started.AddSeconds(5));
    }

    private sealed class CancellingLauncher(CancellationTokenSource cts) : IGameLauncher
    {
        public bool IsRunning(GameInstall install) => false;
        public void Launch(GameInstall install) => cts.Cancel();
    }

    [Fact]
    public void Cancelling_while_waiting_removes_the_request()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        using var cts = new CancellationTokenSource();

        Assert.ThrowsAny<OperationCanceledException>(() => new DumpRunner(new CancellingLauncher(cts)) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromSeconds(30), null, cts.Token));

        Assert.False(File.Exists(DumpRunner.RequestPath(install)));
        Assert.Empty(LeftoverDumpFolders(ws));
    }

    [Fact]
    public void Steam_launcher_without_an_app_id_explains_what_to_do()
    {
        using var game = new FakeGame();
        var ex = Assert.Throws<TyrantException>(() => new SteamLauncher().Launch(new GameInstall(game.Root, null)));
        Assert.Contains("Steam app id", ex.Message);
        Assert.DoesNotContain("while 'tyrant dump run' waits", ex.Message);
    }

    [Fact]
    public void A_file_briefly_open_in_the_old_data_does_not_lose_the_dump()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        var old = Path.Combine(ws.DataDir, "old.txt");
        File.WriteAllText(old, "previous dump");
        FileStream? held = null;
        var launcher = new FakePluginLauncher(2, _ => held = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read));
        using var releaseLater = new Timer(_ => held?.Dispose(), null, 600, Timeout.Infinite);

        var manifest = new DumpRunner(launcher) { PollInterval = TimeSpan.FromMilliseconds(10) }
            .Run(install, ws, TimeSpan.FromSeconds(10), null, CancellationToken.None);

        Assert.Equal(2, manifest.Counts["PrehistoricKingdom.AnimalData"]);
        Assert.False(File.Exists(old));
        Assert.Empty(LeftoverDumpFolders(ws));
    }

    /// <summary>Like FakePluginLauncher, but keeps a file of the new dump open so it cannot be moved into place.</summary>
    private sealed class LockingPluginLauncher : IGameLauncher, IDisposable
    {
        private FileStream? _lock;

        public bool IsRunning(GameInstall install) => false;

        public void Launch(GameInstall install)
        {
            new FakePluginLauncher(1).Launch(install);
            var output = JsonDocument.Parse(File.ReadAllText(DumpRunner.RequestPath(install))).RootElement.GetProperty("outputDir").GetString()!;
            _lock = new FileStream(Path.Combine(output, "manifest.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        public void Dispose() => _lock?.Dispose();
    }

    [Fact]
    public void A_dump_that_cannot_be_moved_into_place_keeps_the_previous_data()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        Directory.CreateDirectory(ws.DataDir);
        File.WriteAllText(Path.Combine(ws.DataDir, "previous.txt"), "old dump");
        using var launcher = new LockingPluginLauncher();

        var ex = Assert.Throws<TyrantException>(() => new DumpRunner(launcher, moveAttempts: 2).Run(install, ws, TimeSpan.FromSeconds(30), null, CancellationToken.None));

        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        Assert.Contains("previous", ex.Message);
        Assert.True(File.Exists(Path.Combine(ws.DataDir, "previous.txt")));
        Assert.DoesNotContain(LeftoverDumpFolders(ws), n => n.StartsWith("data.old-", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A game that runs for a number of polls after the launch and then closes; onLaunch plays what it does.</summary>
    private sealed class ClosingGame(int polls, Action<GameInstall>? onLaunch = null) : IGameLauncher
    {
        private int _left = -1;

        public bool IsRunning(GameInstall install) => _left > 0 && _left-- > 0;

        public void Launch(GameInstall install)
        {
            _left = polls;
            onLaunch?.Invoke(install);
        }
    }

    private static void WriteLog(GameInstall install, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ModLoaderInstaller.LogPath(install))!);
        File.WriteAllText(ModLoaderInstaller.LogPath(install), text);
    }

    private static TyrantException Fails(GameInstall install, IGameLauncher launcher, TimeSpan timeout, TimeSpan? start = null) =>
        Assert.Throws<TyrantException>(() => new DumpRunner(launcher)
            {
                PollInterval = TimeSpan.FromMilliseconds(10), ExitGrace = TimeSpan.FromMilliseconds(50), LoaderTimeout = TimeSpan.FromMilliseconds(300), DumperTimeout = TimeSpan.FromMilliseconds(600), StartTimeout = start ?? TimeSpan.FromMinutes(5),
            }
            .Run(install, Workspace.Create(TempDir(), install), timeout, null, CancellationToken.None));

    [Fact]
    public void A_game_that_closes_without_a_dump_fails_at_once_and_says_why()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var launcher = new ClosingGame(3, i => WriteLog(i,
            "[09:54:55.068] Tyrant Framework v0.2.2\n[09:55:01.000] [Tyrant_Dumper] Game databases found; waiting 5 s for localization.\n"
            + "[09:55:10.000] [ERROR] [Tyrant_Dumper] Could not write the dump: System.IO.IOException: Disk full\n  at System.IO.File.WriteAllText\n"));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var ex = Fails(install, launcher, TimeSpan.FromSeconds(30));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        var firstLine = ex.Message.Split('\n')[0]; // all the status line has room for
        Assert.Contains("closed before", firstLine);
        Assert.Contains("Disk full", firstLine);
    }

    [Fact]
    public void Without_an_error_the_message_names_the_dumpers_last_step()
    {
        using var game = new FakeGame();
        var install = Installed(game);

        var ex = Fails(install, new ClosingGame(3, i => WriteLog(i, "[1] [Tyrant_Dumper] Dump requested (x) -> y\n[2] something else\n")), TimeSpan.FromSeconds(30));

        Assert.Contains("Dump requested", ex.Message.Split('\n')[0]);
    }

    [Fact]
    public void A_dump_written_just_before_the_game_closes_still_counts()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);

        var manifest = new DumpRunner(new ClosingGame(1, i => new FakePluginLauncher(2).Launch(i))) { PollInterval = TimeSpan.FromMilliseconds(10), ExitGrace = TimeSpan.Zero }
            .Run(install, ws, TimeSpan.FromSeconds(5), null, CancellationToken.None);

        Assert.Equal(2, manifest.Counts["PrehistoricKingdom.AnimalData"]);
    }

    [Fact]
    public void A_game_that_never_starts_is_reported_before_the_whole_timeout()
    {
        using var game = new FakeGame();
        var ex = Fails(Installed(game), new SilentLauncher(), TimeSpan.FromMinutes(5), start: TimeSpan.FromMilliseconds(100));

        Assert.Equal(TyrantErrorCode.DumpTimeout, ex.Code);
        Assert.Contains("did not start", ex.Message);
        Assert.Contains("Steam", ex.Message);
    }

    [Fact]
    public void A_log_from_an_earlier_start_is_not_shown_as_this_ones()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        WriteLog(install, "[ERROR] an old problem\n");
        File.SetLastWriteTimeUtc(ModLoaderInstaller.LogPath(install), DateTime.UtcNow.AddDays(-2));

        var ex = Fails(install, new ClosingGame(3), TimeSpan.FromSeconds(30));

        Assert.DoesNotContain("an old problem", ex.Message);
        Assert.Contains("MelonLoader did not start", ex.Message);
    }

    [Fact]
    public void The_dumper_gives_up_before_tyrant_does_so_its_reason_arrives()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var ws = Workspace.Create(TempDir(), install);
        using var cts = new CancellationTokenSource();
        string? request = null;
        var launcher = new ClosingGame(1, i => { request = File.ReadAllText(DumpRunner.RequestPath(i)); cts.Cancel(); });

        Assert.ThrowsAny<OperationCanceledException>(() => new DumpRunner(launcher).Run(install, ws, DumpRunner.DefaultTimeout, null, cts.Token));

        Assert.Equal(DumpRunner.DefaultTimeout.TotalSeconds - 60, JsonDocument.Parse(request!).RootElement.GetProperty("timeoutSeconds").GetDouble());
    }

    [Fact]
    public void A_dumper_that_could_not_write_its_dump_reports_the_reason()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var launcher = new ClosingGame(1000, i =>
        {
            var request = JsonDocument.Parse(File.ReadAllText(DumpRunner.RequestPath(i))).RootElement;
            var manifest = new DumpManifest { RequestId = request.GetProperty("requestId").GetString()!, BuildGuid = "b" };
            manifest.Counts["PrehistoricKingdom.AnimalData"] = 3; // some objects were written before it failed
            DumpWriter.WriteFailure(request.GetProperty("outputDir").GetString()!, manifest, "Could not write the dump: Disk full");
        });

        var ex = Fails(install, launcher, TimeSpan.FromSeconds(30));

        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        Assert.Contains("Disk full", ex.Message);
    }

    [Fact]
    public void A_game_that_runs_without_melonloader_is_not_waited_for()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var ex = Fails(install, new ClosingGame(int.MaxValue), TimeSpan.FromSeconds(60)); // the game stays open at its menu

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20));
        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        Assert.Contains("MelonLoader did not start", ex.Message);
    }

    [Fact]
    public void Without_melonloader_the_game_is_not_started_at_all()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        File.Delete(Path.Combine(game.Root, "version.dll"));
        var launcher = new CapturingLauncher();

        var ex = Fails(install, launcher, TimeSpan.FromSeconds(1));

        Assert.Equal(TyrantErrorCode.DumperNotInstalled, ex.Code);
        Assert.Equal(FixAction.InstallDumper, ex.Fix);
        Assert.Contains("MelonLoader", ex.Message);
        Assert.Null(launcher.Request);
    }

    [Fact]
    public void Melonloader_without_the_dumper_is_not_waited_for()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var launcher = new ClosingGame(int.MaxValue, i => WriteLog(i,
            "[1] MelonLoader v0.6.1 Open-Beta\n[2] [ERROR] Failed to load Melon Assembly from 'Mods/Tyrant.Dumper.dll'\n[3] [ERROR] [Other_Mod] something else\n"));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var ex = Fails(install, launcher, TimeSpan.FromSeconds(60));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20));
        Assert.Equal(TyrantErrorCode.DumpFailed, ex.Code);
        var firstLine = ex.Message.Split('\n')[0];
        Assert.Contains("did not load Tyrant's data dumper", firstLine);
        Assert.Contains("v0.6.1", firstLine); // a MelonLoader of the player's own can be too old
        Assert.Contains("Failed to load Melon Assembly", firstLine); // the dumper's error, not the other mod's
    }

    [Fact]
    public void A_dumper_that_is_still_at_work_is_waited_for()
    {
        using var game = new FakeGame();
        var install = Installed(game);
        var launcher = new ClosingGame(int.MaxValue, i => WriteLog(i, "[1] MelonLoader v0.7.3 Open-Beta\n[2] [Tyrant_Dumper] Dump requested (x) -> y\n"));

        var ex = Fails(install, launcher, TimeSpan.FromSeconds(2));

        Assert.Equal(TyrantErrorCode.DumpTimeout, ex.Code); // the whole timeout, not the dumper's
    }

    [Theory]
    [InlineData(false, null, "Steam to start the game")]
    [InlineData(true, null, "MelonLoader to start")]
    [InlineData(true, "[1] MelonLoader v0.7.3 Open-Beta\n", "MelonLoader to load the mods")]
    [InlineData(true, "[1] Tyrant Dumper v1.1.1\n[2] [Tyrant_Dumper] Dump requested (x) -> y\n", "the game to load its data")]
    [InlineData(true, "[2] [Tyrant_Dumper] Dump requested (x) -> y\n[3] [Tyrant_Dumper] Game databases found; waiting 5 s\n", "the data to be written")]
    public void The_progress_text_says_what_is_being_waited_for(bool running, string? log, string stage)
    {
        Assert.Equal(stage, DumpRunner.WaitingFor(running, log?.Split('\n')));
    }
}
