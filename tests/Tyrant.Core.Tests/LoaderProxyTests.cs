using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Tyrant.Core.Dumping;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;

namespace Tyrant.Core.Tests;

/// <summary>MelonLoader 0.7.4 starts from winhttp.dll instead of version.dll: which proxy DLLs are MelonLoader's, and what is left of an older one.</summary>
public class LoaderProxyTests
{
    /// <summary>A DLL whose version info says MelonLoader and this version: Tyrant.Core.dll with its (equally long) name and its version changed.</summary>
    private static byte[] MelonLoaderDll(int major, int minor, int build)
    {
        var bytes = File.ReadAllBytes(typeof(ModLoaderInstaller).Assembly.Location);
        byte[] from = Encoding.Unicode.GetBytes("Tyrant.Core"), to = Encoding.Unicode.GetBytes("MelonLoader");
        for (var at = bytes.AsSpan().IndexOf(from); at >= 0; at = bytes.AsSpan().IndexOf(from)) to.CopyTo(bytes, at);
        var fixedInfo = bytes.AsSpan().IndexOf(new byte[] { 0xBD, 0x04, 0xEF, 0xFE });
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fixedInfo + 8), (uint)(major << 16 | minor));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fixedInfo + 12), (uint)(build << 16));
        return bytes;
    }

    private static void Loader(FakeGame game, string proxy, int build, bool folder = true)
    {
        File.WriteAllBytes(Path.Combine(game.Root, proxy), MelonLoaderDll(0, 7, build));
        if (!folder) return;
        var dir = Directory.CreateDirectory(Path.Combine(game.Root, "MelonLoader", "net35")).FullName;
        File.WriteAllBytes(Path.Combine(dir, "MelonLoader.dll"), MelonLoaderDll(0, 7, build));
    }

    /// <summary>The release Tyrant installs: version.dll and the folder, both 0.7.3.</summary>
    private static (string Path, string Sha) PinnedZip(bool broken = false)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("tyrant-tests-").FullName, "MelonLoader.x64.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            foreach (var name in new[] { "version.dll", "MelonLoader/net35/MelonLoader.dll" })
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(MelonLoaderDll(0, 7, 3));
            }
            if (broken) zip.CreateEntry("Mods/blocked.dll").Open().Dispose();
        }
        return (path, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant());
    }

    private static string Shipped()
    {
        var dir = Directory.CreateTempSubdirectory("tyrant-tests-").FullName;
        foreach (var name in new[] { "Tyrant.Dumper.dll", "Tyrant.Framework.dll", "Tyrant.Framework.Core.dll" }) File.WriteAllText(Path.Combine(dir, name), name);
        return dir;
    }

    private static bool Has(FakeGame game, string file) => File.Exists(Path.Combine(game.Root, file));

    [Theory]
    [InlineData("winhttp.dll", 5)] // 0.7.4 and newer
    [InlineData("winmm.dll", 3)] // renamed by the player
    public void A_melonloader_that_starts_from_another_dll_is_used(string proxy, int build)
    {
        using var game = new FakeGame();
        Loader(game, proxy, build);
        var install = new GameInstall(game.Root, null);

        Assert.Equal(InstallState.LoaderOnly, ModLoaderInstaller.GetState(install));
        var record = new ModLoaderInstaller().Install(install, null, Shipped());

        Assert.False(record.InstalledLoader);
        Assert.True(Has(game, proxy));
        Assert.False(Has(game, "version.dll"));
        Assert.False(ModLoaderInstaller.NeedsLoader(install));
    }

    [Fact]
    public void A_winhttp_that_is_not_melonloaders_is_still_a_conflict()
    {
        using var game = new FakeGame();
        Loader(game, "version.dll", 3);
        File.WriteAllText(Path.Combine(game.Root, "winhttp.dll"), "doorstop");
        var install = new GameInstall(game.Root, null);

        Assert.Equal(InstallState.Conflict, ModLoaderInstaller.GetState(install));
        Assert.Contains("winhttp.dll", Assert.Throws<TyrantException>(() => new ModLoaderInstaller().Install(install, null, Shipped())).Message);
    }

    [Theory]
    [InlineData(3, 5, "winhttp.dll", "version.dll")] // 0.7.5 unzipped over Tyrant's 0.7.3
    [InlineData(5, 3, "version.dll", "winhttp.dll")] // and back to 0.7.3
    public void The_proxy_an_older_or_newer_melonloader_left_is_removed_by_the_update(int before, int after, string kept, string stale)
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var shipped = Shipped();
        Loader(game, stale, before);
        new ModLoaderInstaller().Install(install, null, shipped);
        Assert.Equal(FrameworkState.Current, ModLoaderInstaller.FrameworkStatus(install, shipped));

        Loader(game, kept, after); // both would start: the game loads MelonLoader twice

        Assert.Equal([stale], ModLoaderInstaller.StaleProxies(install));
        Assert.Equal(FrameworkState.Outdated, ModLoaderInstaller.FrameworkStatus(install, shipped));
        new ModLoaderInstaller().Install(install, null, shipped);
        Assert.True(Has(game, kept));
        Assert.False(Has(game, stale));
        Assert.Equal(FrameworkState.Current, ModLoaderInstaller.FrameworkStatus(install, shipped));
    }

    [Fact]
    public void One_proxy_or_another_tools_dll_is_never_stale()
    {
        using var game = new FakeGame();
        Loader(game, "winhttp.dll", 5);
        File.WriteAllText(Path.Combine(game.Root, "d3d11.dll"), "a graphics tool");

        Assert.Empty(ModLoaderInstaller.StaleProxies(new GameInstall(game.Root, null)));
    }

    [Fact]
    public void Putting_melonloader_back_never_mixes_two_versions()
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var (zip, sha) = PinnedZip();
        new ModLoaderInstaller(sha).Install(install, zip, Shipped());
        Loader(game, "winhttp.dll", 5);
        File.WriteAllText(Path.Combine(game.Root, "MelonLoader", "net35", "only-in-075.dll"), "new");
        File.Delete(Path.Combine(game.Root, "winhttp.dll")); // an antivirus took it
        File.Delete(Path.Combine(game.Root, "version.dll"));

        new ModLoaderInstaller(sha).Install(install, zip, Shipped());

        Assert.True(Has(game, "version.dll"));
        Assert.Equal("0.7.3", ModLoaderInstaller.LoaderVersionInGame(install));
        Assert.False(Has(game, "MelonLoader/net35/only-in-075.dll"));
        Assert.Empty(Directory.GetFileSystemEntries(game.Root, "*tyrant-old*"));
    }

    [Fact]
    public void A_failed_restore_puts_the_other_version_back()
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var (zip, sha) = PinnedZip();
        new ModLoaderInstaller(sha).Install(install, zip, Shipped());
        Loader(game, "winhttp.dll", 5);
        File.Delete(Path.Combine(game.Root, "winhttp.dll"));
        File.Delete(Path.Combine(game.Root, "version.dll"));
        var (broken, brokenSha) = PinnedZip(broken: true);
        Directory.CreateDirectory(Path.Combine(game.Root, "Mods", "blocked.dll")); // a folder where a file must go

        Assert.Throws<TyrantException>(() => new ModLoaderInstaller(brokenSha).Install(install, broken, Shipped()));

        Assert.Equal("0.7.5", ModLoaderInstaller.LoaderVersionInGame(install));
        Assert.Empty(Directory.GetFileSystemEntries(game.Root, "*tyrant-old*"));
    }

    [Fact]
    public void Uninstall_also_removes_the_proxy_of_a_newer_melonloader()
    {
        using var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var before = Directory.GetFileSystemEntries(game.Root, "*", SearchOption.AllDirectories).Order().ToList();
        var (zip, sha) = PinnedZip();
        new ModLoaderInstaller(sha).Install(install, zip, Shipped());
        Loader(game, "winhttp.dll", 5); // the player updated MelonLoader

        Assert.True(new ModLoaderInstaller(sha).Uninstall(install).RemovedLoader);

        Assert.Equal(before, Directory.GetFileSystemEntries(game.Root, "*", SearchOption.AllDirectories).Order().ToList());
    }

    [Fact]
    public void A_proxy_left_without_its_melonloader_folder_is_replaced()
    {
        using var game = new FakeGame();
        Loader(game, "winhttp.dll", 5, folder: false);
        var install = new GameInstall(game.Root, null);
        var (zip, sha) = PinnedZip();

        Assert.Equal(InstallState.NotInstalled, ModLoaderInstaller.GetState(install));
        new ModLoaderInstaller(sha).Install(install, zip, Shipped());

        Assert.True(Has(game, "version.dll"));
        Assert.False(Has(game, "winhttp.dll"));
    }
}
