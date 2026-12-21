using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Dumping;

public enum FrameworkState
{
    Missing,
    Current,

    /// <summary>A Tyrant file in the game (framework or data dumper) is missing or differs from the one this Tyrant ships, or MelonLoader is gone or would start twice; installing again repairs it.</summary>
    Outdated,
}

public enum InstallState
{
    /// <summary>No mod loader and no proxy DLL.</summary>
    NotInstalled,

    /// <summary>Someone's MelonLoader is present but our mod is not.</summary>
    LoaderOnly,

    /// <summary>Our mod (and its install record) is present.</summary>
    Installed,

    /// <summary>Another loader (BepInEx) or an unknown version.dll or winhttp.dll — must not be touched.</summary>
    Conflict,
}

/// <summary>What we added to the game folder; stored in UserData/Tyrant/install.json.</summary>
public sealed record InstallRecord(bool InstalledLoader, List<string> Files, List<string> CreatedDirs);

/// <summary>
/// KeptLooks: animals' looks saved in parks (UserData/Tyrant/Looks) stayed; KeptMasks: the player's mask images
/// (UserData/Tyrant/Masks, which looks point at) stayed. Both are the player's, not Tyrant's install.
/// </summary>
public sealed record UninstallResult(bool RemovedLoader, string? Note, bool KeptLooks = false, bool KeptMasks = false);

/// <summary>
/// Installs MelonLoader (pinned, checksum-verified official release) and Tyrant's game mods (the dumper and the modding framework), reversibly. Installs roll back on
/// failure; uninstall deletes its record last so a failed uninstall can be retried.
/// </summary>
public sealed class ModLoaderInstaller(string expectedSha256 = ModLoaderInstaller.Sha256, Func<GameInstall, bool>? isGameRunning = null)
{
    public const string LoaderName = "MelonLoader";
    public const string Version = "0.7.3";
    public const string ZipFileName = "MelonLoader.x64.zip";
    public const string DownloadUrl = "https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/" + ZipFileName;
    public const string Sha256 = "5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416";

    private const string ModFile = "Tyrant.Dumper.dll";
    public const string FrameworkFile = "Tyrant.Framework.dll";

    /// <summary>The DLLs that go into Mods/ (MelonLoader loads them); every other Tyrant.*.dll is a library for UserLibs/.</summary>
    private static readonly HashSet<string> MelonModFiles = new(StringComparer.OrdinalIgnoreCase) { ModFile, FrameworkFile };
    private const string RecordFile = "install.json";
    private const string RequestFile = "tyrant.dumper.request.json";

    /// <summary>Per-animal looks the in-game editor saves (UserData/Tyrant/Looks): uninstall keeps them.</summary>
    public const string LooksFolder = "Looks";

    /// <summary>The player's own mask images for the in-game editor (UserData/Tyrant/Masks), which looks point at: uninstall keeps them.</summary>
    public const string MasksFolder = "Masks";

    /// <summary>Folders MelonLoader uses at runtime; pre-created on a fresh install so uninstall can remove them.</summary>
    private static readonly string[] RuntimeDirs = ["Mods", "Plugins", "UserData", "UserLibs"];

    /// <summary>Entries MelonLoader itself (or we) put in UserData; anything else belongs to another mod.</summary>
    private static readonly HashSet<string> KnownUserData = new(StringComparer.OrdinalIgnoreCase)
    {
        "MelonPreferences.cfg", "Loader.cfg", "MelonStartScreen", "Tyrant", RequestFile,
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string RecordDir(GameInstall install) => Path.Combine(install.RootDir, "UserData", "Tyrant");

    /// <summary>Where installed Tyrant mods live: &lt;game&gt;/UserData/Tyrant/Mods/&lt;id&gt;.</summary>
    public static string ModsDir(GameInstall install) => Path.Combine(RecordDir(install), "Mods");

    public static bool HasFramework(GameInstall install) =>
        File.Exists(Path.Combine(install.RootDir, "Mods", FrameworkFile)) && File.Exists(Path.Combine(RecordDir(install), RecordFile));

    /// <summary>The framework writes a performance report to the game's log (read when the game starts).</summary>
    public static bool PerformanceReportOn(GameInstall install) => PerformanceSwitch.IsOn(RecordDir(install));

    public static void SetPerformanceReport(GameInstall install, bool on)
    {
        if (!HasFramework(install))
            throw new TyrantException(TyrantErrorCode.FrameworkMissing,
                "Tyrant's framework is not in the game yet; install Tyrant into the game first (Workspace tab).", FixAction.InstallDumper);
        try
        {
            PerformanceSwitch.Set(RecordDir(install), on);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed,
                $"The performance report could not be switched {(on ? "on" : "off")}: {ex.Message}", FixAction.None, ex);
        }
    }

    /// <summary>What to tell the user after switching it.</summary>
    public static string PerformanceReportSummary(GameInstall install, bool on) => on
        ? $"The performance report is on from the next start of the game: play in a park for a few minutes, then send {LogPath(install)}."
        : "The performance report is off from the next start of the game.";

    /// <summary>The framework's files in componentDir and where each goes in the game: the mod in Mods/, its libraries in UserLibs/.</summary>
    public static IReadOnlyList<(string Source, string Relative)> FrameworkLayout(string componentDir) =>
        Layout(componentDir, "Tyrant.Framework*.dll");

    private static IReadOnlyList<(string Source, string Relative)> Layout(string componentDir, string pattern) =>
        (Directory.Exists(componentDir) ? Directory.GetFiles(componentDir, pattern) : [])
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => (f, (MelonModFiles.Contains(Path.GetFileName(f)) ? "Mods/" : "UserLibs/") + Path.GetFileName(f)))
            .ToList();

    /// <summary>The framework version in the game ("0.3.0"), from its DLL's file version; null when missing or unversioned.</summary>
    public static string? InstalledFrameworkVersion(GameInstall install) => FileVersion(Path.Combine(install.RootDir, "Mods", FrameworkFile));

    /// <summary>MelonLoader's version in the game, when its DLL says.</summary>
    public static string? LoaderVersionInGame(GameInstall install) =>
        FileVersion(Path.Combine(install.RootDir, "MelonLoader", "net6", "MelonLoader.dll"))
        ?? FileVersion(Path.Combine(install.RootDir, "MelonLoader", "net35", "MelonLoader.dll"));

    private static string? FileVersion(string path)
    {
        if (!File.Exists(path)) return null;
        var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        return info.FileVersion is null ? null : $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}";
    }

    /// <summary>Compares the DLLs Tyrant ships (componentDir), the data dumper's too, with the game's, by SHA-256. Missing: Tyrant is not installed.</summary>
    public static FrameworkState FrameworkStatus(GameInstall install, string componentDir)
    {
        if (!File.Exists(Path.Combine(RecordDir(install), RecordFile))) return FrameworkState.Missing;
        if (!HasFramework(install) || GetState(install) == InstallState.Conflict || NeedsLoader(install) || StaleProxies(install).Count > 0) return FrameworkState.Outdated;
        foreach (var (source, relative) in FrameworkLayout(componentDir).Concat(Layout(componentDir, "Tyrant.Dumper*.dll")))
        {
            var installed = Path.Combine(install.RootDir, relative);
            if (!File.Exists(installed) || HashOf(installed) != HashOf(source)) return FrameworkState.Outdated;
        }
        return FrameworkState.Current;
    }

    public static string RequestPath(GameInstall install) => Path.Combine(install.RootDir, "UserData", RequestFile);

    public static string LogPath(GameInstall install) => Path.Combine(install.RootDir, "MelonLoader", "Latest.log");

    /// <summary>One-line result of an install, shared by the CLI and the app.</summary>
    /// <param name="removed"><see cref="StaleProxies"/> before the install: what it removed from the game folder.</param>
    public static string InstallSummary(InstallState before, InstallRecord record, IReadOnlyList<string>? removed = null) =>
        Summary(before, record) + (removed is { Count: > 0 } ? $" Removed {string.Join(", ", removed)}, left by another MelonLoader version (it started twice)." : "");

    private static string Summary(InstallState before, InstallRecord record) => before switch
    {
        InstallState.Installed => "Updated Tyrant's dumper and framework; they were already installed (MelonLoader too, if it was missing).",
        InstallState.NotInstalled => $"Installed {LoaderName} {Version} and Tyrant's dumper and framework ({record.Files.Count} files added to the game folder).",
        _ => $"Added Tyrant's dumper and framework to your existing {LoaderName}.",
    };

    /// <summary>One-line result of an uninstall, shared by the CLI and the app.</summary>
    public static string UninstallSummary(UninstallResult result) =>
        (result.RemovedLoader
            ? result.KeptLooks || result.KeptMasks
                ? $"Removed MelonLoader, Tyrant's dumper and framework, and the installed mods; the game folder is back to vanilla but for your {(result.KeptLooks ? "animals' looks" : "mask images")}."
                : "Removed MelonLoader, Tyrant's dumper and framework, and the installed mods; the game folder is back to vanilla."
            : "Removed Tyrant's dumper, framework and installed mods.")
        + (result.KeptLooks ? " Animals' looks saved in parks stay in UserData\\Tyrant\\Looks, for when Tyrant is installed again." : "")
        + (result.KeptMasks ? " Your mask images (which looks may use) stay in UserData\\Tyrant\\Masks." : "")
        + (result.Note is null ? "" : " " + result.Note);

    public static InstallState GetState(GameInstall install)
    {
        var root = install.RootDir;
        var recorded = File.Exists(Path.Combine(RecordDir(install), RecordFile));
        // MelonLoader starts from winhttp.dll since 0.7.4 (version.dll before), a name BepInEx uses too: its version info tells.
        var own = OwnProxies(root);
        bool Unknown(string proxy) => File.Exists(Path.Combine(root, proxy)) && !own.Contains(proxy);
        if (File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.dll")) || Unknown("winhttp.dll")) return InstallState.Conflict;
        // Another tool's version.dll is in the way only while MelonLoader still has to go there: one that starts from another DLL works beside it.
        var works = Directory.Exists(Path.Combine(root, LoaderName)) && own.Count > 0;
        if (!works && Unknown("version.dll")) return InstallState.Conflict;
        if (recorded) return InstallState.Installed;
        return works ? InstallState.LoaderOnly : InstallState.NotInstalled;
    }

    /// <summary>The DLL names MelonLoader can start from; players rename version.dll when another tool uses it.</summary>
    private static readonly string[] LoaderProxies = ["version.dll", "winmm.dll", "winhttp.dll", "dinput8.dll", "dsound.dll", "ddraw.dll", "d3d8.dll", "d3d9.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "msacm32.dll", "psapi.dll"];

    /// <summary>The proxies in the game folder that are MelonLoader's, whatever they are called (their version info says so).</summary>
    private static List<string> OwnProxies(string root) => LoaderProxies.Where(f =>
        Path.Combine(root, f) is var path && File.Exists(path)
        && System.Diagnostics.FileVersionInfo.GetVersionInfo(path).ProductName?.StartsWith(LoaderName, StringComparison.OrdinalIgnoreCase) == true).ToList();

    /// <summary>
    /// MelonLoader proxies left by another version: 0.7.4 moved from version.dll to winhttp.dll, so unzipping it over an older one
    /// leaves both, the game loads both and MelonLoader starts twice. The one of the version in the MelonLoader folder stays.
    /// </summary>
    public static IReadOnlyList<string> StaleProxies(GameInstall install)
    {
        var own = OwnProxies(install.RootDir);
        if (own.Count < 2) return [];
        var loader = LoaderVersionInGame(install);
        System.Version VersionOf(string proxy) => System.Version.TryParse(FileVersion(Path.Combine(install.RootDir, proxy)), out var v) ? v : new System.Version(0, 0);
        var keep = own.OrderByDescending(f => loader != null && VersionOf(f).ToString() == loader).ThenByDescending(VersionOf).First();
        return own.Where(f => f != keep).ToList();
    }

    /// <summary>Whether installing must bring MelonLoader: a first install, or one whose MelonLoader was removed since (by hand, a reinstalled game, an antivirus).</summary>
    public static bool NeedsLoader(GameInstall install) => GetState(install) switch
    {
        InstallState.NotInstalled => true,
        InstallState.Installed => !Directory.Exists(Path.Combine(install.RootDir, "MelonLoader")) || OwnProxies(install.RootDir).Count == 0,
        _ => false,
    };

    public static InstallRecord? ReadRecord(GameInstall install)
    {
        var path = Path.Combine(RecordDir(install), RecordFile);
        if (!File.Exists(path)) return null;
        try
        {
            var record = JsonSerializer.Deserialize<InstallRecord>(File.ReadAllText(path), Json);
            return record is null ? null : record with { Files = record.Files ?? [], CreatedDirs = record.CreatedDirs ?? [] };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Installs MelonLoader from loaderZip when the game has none (the archive is ignored otherwise) plus the dumper mod.</summary>
    public InstallRecord Install(GameInstall install, string? loaderZip, string dumperDir)
    {
        RefuseWhileRunning(install, "installing");
        var state = GetState(install);
        var needsLoader = NeedsLoader(install);
        if (state == InstallState.Conflict)
            throw new TyrantException(TyrantErrorCode.ModLoaderConflict,
                "The game folder has another mod loader (BepInEx) or a version.dll or winhttp.dll that is not MelonLoader's. Remove it before installing MelonLoader.");
        if (needsLoader)
        {
            if (loaderZip is null)
                throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"The {LoaderName} {Version} archive is needed to install it.");
            VerifyChecksum(loaderZip);
        }

        var dumperFiles = Directory.Exists(dumperDir)
            ? Directory.GetFiles(dumperDir, "Tyrant.Dumper*.dll").Concat(Directory.GetFiles(dumperDir, "Tyrant.Framework*.dll")).ToArray()
            : [];
        if (!dumperFiles.Any(f => string.Equals(Path.GetFileName(f), ModFile, StringComparison.OrdinalIgnoreCase)))
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"The dumper mod files are missing from '{dumperDir}'. Rebuild Tyrant.");
        if (!dumperFiles.Any(f => string.Equals(Path.GetFileName(f), FrameworkFile, StringComparison.OrdinalIgnoreCase)))
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"{FrameworkFile} is missing from '{dumperDir}'. Rebuild Tyrant.");

        var previous = ReadRecord(install);
        var files = new List<string>(previous?.Files ?? []);
        var createdDirs = new List<string>(previous?.CreatedDirs ?? []);
        var installedLoader = previous?.InstalledLoader ?? false;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install.RootDir)) + Path.DirectorySeparatorChar;

        // What this call added, so a failure can be rolled back without touching anything that was there before.
        var addedFiles = new List<string>();
        var addedDirs = new List<string>();
        // MelonLoader files of another version, set aside until the install has worked: two versions mixed do not start.
        var aside = Path.Combine(root, LoaderName + ".tyrant-old-" + Guid.NewGuid().ToString("N"));
        var setAside = new List<string>();
        void SetAside(string relative)
        {
            Directory.CreateDirectory(aside);
            Directory.Move(Path.Combine(root, relative), Path.Combine(aside, relative)); // files too
            setAside.Add(relative);
        }
        void EnsureTopDir(string dir)
        {
            if (Directory.Exists(Path.Combine(root, dir)) || createdDirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(Path.Combine(root, dir));
            addedDirs.Add(dir);
        }

        try
        {
            foreach (var proxy in needsLoader ? OwnProxies(root) : StaleProxies(install)) SetAside(proxy);
            if (needsLoader && LoaderVersionInGame(install) is { } other && other != Version) SetAside(LoaderName);
            if (needsLoader)
            {
                using var zip = ZipFile.OpenRead(loaderZip!);
                var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                foreach (var entry in entries)
                    if (!Path.GetFullPath(Path.Combine(root, entry.FullName)).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"The MelonLoader archive contains an unsafe path '{entry.FullName}'.");

                foreach (var dir in entries.Select(e => e.FullName.Replace('\\', '/')).Where(n => n.Contains('/')).Select(n => n[..n.IndexOf('/')])
                             .Concat(RuntimeDirs).Distinct(StringComparer.OrdinalIgnoreCase))
                    EnsureTopDir(dir);

                foreach (var entry in entries)
                {
                    var relative = entry.FullName.Replace('\\', '/');
                    var destination = Path.GetFullPath(Path.Combine(root, relative));
                    if (File.Exists(destination)) continue; // never overwrite anything already in the game folder
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination);
                    addedFiles.Add(relative);
                }
                installedLoader = true;
            }

            EnsureTopDir("Mods");
            EnsureTopDir("UserLibs");
            EnsureTopDir("UserData");
            foreach (var file in dumperFiles)
            {
                var name = Path.GetFileName(file);
                var relative = MelonModFiles.Contains(name) ? $"Mods/{name}" : $"UserLibs/{name}";
                var destination = Path.Combine(root, relative);
                var existed = File.Exists(destination);
                File.Copy(file, destination, overwrite: true); // our own files
                if (!existed) addedFiles.Add(relative);
            }

            files.RemoveAll(f => setAside.Contains(f, StringComparer.OrdinalIgnoreCase));
            files.AddRange(addedFiles.Where(f => !files.Contains(f)));
            createdDirs.AddRange(addedDirs);
            var record = new InstallRecord(installedLoader, files, createdDirs);
            Directory.CreateDirectory(RecordDir(install));
            File.WriteAllText(Path.Combine(RecordDir(install), RecordFile), JsonSerializer.Serialize(record, Json));
            DropSetAside(aside);
            return record;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or TyrantException)
        {
            RollBack(root, aside, addedFiles, addedDirs, setAside);
            if (ex is TyrantException) throw;
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed,
                $"Installing into the game folder failed and was rolled back (antivirus? game running?): {ex.Message}", FixAction.None, ex);
        }
    }

    public UninstallResult Uninstall(GameInstall install)
    {
        RefuseWhileRunning(install, "uninstalling");
        var record = ReadRecord(install)
            ?? throw new TyrantException(TyrantErrorCode.DumperNotInstalled, "Tyrant's dumper is not installed in this game folder.");
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install.RootDir));
        ValidateRecord(record, root);

        try
        {
            foreach (var file in record.Files.Where(IsOurModFile))
                DeleteFile(Path.Combine(root, file));
            DeleteFile(RequestPath(install));

            UninstallResult result;
            var foreign = ForeignContent(root);
            if (record.InstalledLoader && foreign is null)
            {
                foreach (var dir in record.CreatedDirs.Where(d => !string.Equals(d, "UserData", StringComparison.OrdinalIgnoreCase)))
                {
                    var path = Path.Combine(root, dir);
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true); // ours, including runtime logs/config
                }
                foreach (var file in record.Files.Where(f => !LoaderProxies.Contains(f, StringComparer.OrdinalIgnoreCase)).Concat(OwnProxies(root))) // a newer MelonLoader the player put in starts from another DLL
                    DeleteFile(Path.Combine(root, file));
                result = new UninstallResult(true, null);
            }
            else
            {
                result = new UninstallResult(false, record.InstalledLoader ? $"MelonLoader was kept because {foreign}." : null);
            }

            // The record goes last, so a failure above leaves the install recorded and the uninstall can be retried.
            var (keptLooks, keptMasks) = DeleteRecordDir(install);
            result = result with { KeptLooks = keptLooks, KeptMasks = keptMasks };
            var userData = Path.Combine(root, "UserData");
            if (record.CreatedDirs.Contains("UserData", StringComparer.OrdinalIgnoreCase) && Directory.Exists(userData))
            {
                if ((keptLooks || keptMasks) && result.RemovedLoader)
                    foreach (var entry in Directory.GetFileSystemEntries(userData).Where(e => !string.Equals(Path.GetFileName(e), "Tyrant", StringComparison.OrdinalIgnoreCase)))
                        DeleteEntry(entry); // MelonLoader's own; UserData/Tyrant now holds only the looks and masks
                else if (result.RemovedLoader || !Directory.EnumerateFileSystemEntries(userData).Any())
                    Directory.Delete(userData, recursive: true);
            }
            if (!result.RemovedLoader)
                foreach (var dir in record.CreatedDirs)
                {
                    var path = Path.Combine(root, dir);
                    if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
                }
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed,
                $"Uninstalling failed (is the game running?); uninstall again once it is closed (Workspace → Uninstall from game, or 'tyrant dump uninstall'): {ex.Message}", FixAction.None, ex);
        }
    }

    /// <summary>
    /// Deletes UserData/Tyrant, the install record last, but for the animals' looks (Looks/) and the mask images they may point
    /// at (Masks/), each when it holds any file. Returns which were kept.
    /// </summary>
    private static (bool Looks, bool Masks) DeleteRecordDir(GameInstall install)
    {
        var dir = RecordDir(install);
        bool HasFiles(string folder) => Directory.Exists(Path.Combine(dir, folder)) && Directory.EnumerateFiles(Path.Combine(dir, folder), "*", SearchOption.AllDirectories).Any();
        var (looks, masks) = (HasFiles(LooksFolder), HasFiles(MasksFolder));
        if (!looks && !masks)
        {
            Directory.Delete(dir, recursive: true);
            return (false, false);
        }
        foreach (var entry in Directory.GetFileSystemEntries(dir).Where(e => Path.GetFileName(e) is var name
                     && !(looks && string.Equals(name, LooksFolder, StringComparison.OrdinalIgnoreCase))
                     && !(masks && string.Equals(name, MasksFolder, StringComparison.OrdinalIgnoreCase))
                     && !string.Equals(name, RecordFile, StringComparison.OrdinalIgnoreCase)))
            DeleteEntry(entry);
        DeleteFile(Path.Combine(dir, RecordFile));
        return (looks, masks);
    }

    private static void DeleteEntry(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        else DeleteFile(path);
    }

    /// <summary>Downloads the pinned MelonLoader release into cacheDir (reused when its checksum matches).</summary>
    public static async Task<string> DownloadAsync(HttpClient http, string cacheDir, CancellationToken ct)
    {
        Directory.CreateDirectory(cacheDir);
        var path = Path.Combine(cacheDir, $"MelonLoader-{Version}.x64.zip");
        if (File.Exists(path) && HashOf(path) == Sha256) return path;
        var tmp = path + ".download";
        try
        {
            await using (var source = await http.GetStreamAsync(DownloadUrl, ct))
            await using (var target = File.Create(tmp))
                await source.CopyToAsync(target, ct);
            File.Move(tmp, path, overwrite: true);
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"Downloading MelonLoader {Version} failed: {ex.Message}", FixAction.None, ex);
        }
    }

    /// <summary>Describes content other mods left in MelonLoader's folders, or null when there is none.</summary>
    private static string? ForeignContent(string root)
    {
        foreach (var dir in new[] { "Mods", "Plugins", "UserLibs" })
        {
            var path = Path.Combine(root, dir);
            if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any(e => !Path.GetFileName(e).StartsWith("Tyrant.", StringComparison.OrdinalIgnoreCase)))
                return $"other mods have files in {dir}";
        }
        var userData = Path.Combine(root, "UserData");
        if (Directory.Exists(userData) && Directory.EnumerateFileSystemEntries(userData).Any(e => !KnownUserData.Contains(Path.GetFileName(e))))
            return "other mods have files in UserData";
        return null;
    }

    /// <summary>Refuses records that point outside the game folder (damaged or edited install.json).</summary>
    private static void ValidateRecord(InstallRecord record, string root)
    {
        var prefix = root + Path.DirectorySeparatorChar;
        bool Safe(string relative, bool topLevelOnly) =>
            !string.IsNullOrWhiteSpace(relative) && !Path.IsPathRooted(relative)
            && !relative.Split('/', '\\').Any(s => s is "" or "." or "..")
            && (!topLevelOnly || !relative.Contains('/') && !relative.Contains('\\'))
            && Path.GetFullPath(Path.Combine(root, relative)).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

        if (record.Files.Any(f => !Safe(f, false)) || record.CreatedDirs.Any(d => !Safe(d, true)))
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed,
                "The install record (UserData/Tyrant/install.json) is damaged or points outside the game folder; nothing was removed.");
    }

    private void RefuseWhileRunning(GameInstall install, string action)
    {
        if (isGameRunning?.Invoke(install) == true)
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"Prehistoric Kingdom is running; close the game before {action}.");
    }

    /// <summary>The install is done and recorded: a leftover that cannot be deleted does nothing, so it is no failure.</summary>
    private static void DropSetAside(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void RollBack(string root, string aside, List<string> addedFiles, List<string> addedDirs, List<string> setAside)
    {
        foreach (var file in addedFiles)
            try { DeleteFile(Path.Combine(root, file)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var dir in addedDirs)
            try { if (Directory.Exists(Path.Combine(root, dir))) Directory.Delete(Path.Combine(root, dir), recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var entry in setAside)
            try
            {
                var target = Path.Combine(root, entry);
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true); // the half-extracted new one
                Directory.Move(Path.Combine(aside, entry), target);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (Directory.Exists(aside) && !Directory.EnumerateFileSystemEntries(aside).Any()) DropSetAside(aside); // else what could not go back is still there
    }

    private static bool IsOurModFile(string relative) =>
        relative.StartsWith("Mods/Tyrant.", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("UserLibs/Tyrant.", StringComparison.OrdinalIgnoreCase);

    private static void DeleteFile(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    private void VerifyChecksum(string zip)
    {
        if (!File.Exists(zip)) throw new TyrantException(TyrantErrorCode.DumperInstallFailed, $"MelonLoader archive '{zip}' not found.");
        if (!string.Equals(HashOf(zip), expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new TyrantException(TyrantErrorCode.DumperInstallFailed,
                $"The MelonLoader archive failed its checksum (expected the official {Version} release). Nothing was installed.");
    }

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
