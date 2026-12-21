using Tyrant.Cli;
using Tyrant.Core.Tests;

namespace Tyrant.Cli.Tests;

/// <summary>mod install and mod remove with several ids or --all.</summary>
public sealed class ModBulkCliTests : IDisposable
{
    private readonly FakeGame _game = new();
    private readonly string _ws = Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"), "ws");
    private readonly string _shippedBefore = CliServices.GameModsDir;

    public ModBulkCliTests()
    {
        // A game with the framework of this "Tyrant" in it, so installing a mod needs no download.
        var shipped = Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"), "dumper");
        Directory.CreateDirectory(shipped);
        File.WriteAllText(Path.Combine(shipped, "Tyrant.Framework.dll"), "framework");
        File.WriteAllBytes(Path.Combine(_game.Root, "version.dll"), FakeGame.MelonLoaderDll());
        Directory.CreateDirectory(Path.Combine(_game.Root, "MelonLoader"));
        Directory.CreateDirectory(Path.Combine(_game.Root, "Mods"));
        File.WriteAllText(Path.Combine(_game.Root, "Mods", "Tyrant.Framework.dll"), "framework");
        Directory.CreateDirectory(Path.Combine(_game.Root, "UserData", "Tyrant"));
        File.WriteAllText(Path.Combine(_game.Root, "UserData", "Tyrant", "install.json"), """{"installedLoader":true,"files":[],"createdDirs":[]}""");
        CliServices.GameModsDir = shipped;
        Assert.Equal(ExitCodes.Ok, Run("workspace", "init", _ws, "--game", _game.Root).Code);
        foreach (var id in new[] { "one", "two" }) Mod("new", id);
    }

    public void Dispose()
    {
        CliServices.GameModsDir = _shippedBefore;
        _game.Dispose();
    }

    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var (oldOut, oldErr) = (Console.Out, Console.Error);
        var (o, e) = (new StringWriter(), new StringWriter());
        Console.SetOut(o);
        Console.SetError(e);
        try { return (CliApp.Run(args), o.ToString(), e.ToString()); }
        finally { Console.SetOut(oldOut); Console.SetError(oldErr); }
    }

    private (int Code, string Out, string Err) Mod(params string[] args) => Run(["mod", .. args, "-w", _ws]);

    private string Folder(string id) => Path.Combine(_game.Root, "UserData", "Tyrant", "Mods", id);

    private bool InGame(string id) => File.Exists(Path.Combine(Folder(id), "mod.json"));

    private void SaveLookInGame(string id)
    {
        var folder = Path.Combine(Folder(id), "materials", "species", "Carcharodontosaurus");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "materials.json"), """{"format":1,"species":"Carcharodontosaurus","materials":{"Carch":{"iridescence":{"strength":0.9}}}}""");
    }

    private void OnlyInTheGame(string id)
    {
        Mod("new", id);
        Assert.Equal(ExitCodes.Ok, Mod("install", id).Code);
        Directory.Delete(Path.Combine(_ws, "mods", id), recursive: true);
    }

    [Fact]
    public void Install_takes_several_ids()
    {
        var r = Mod("install", "one", "two", "one");

        Assert.True(r.Code == ExitCodes.Ok, r.Err + r.Out);
        Assert.Contains("Installed 2 mods", r.Out);
        Assert.Equal((true, true), (InGame("one"), InGame("two")));
    }

    [Fact]
    public void Install_goes_on_after_a_mod_that_fails()
    {
        var r = Mod("install", "ghost", "one", "two");

        Assert.Equal(ExitCodes.Partial, r.Code);
        Assert.Contains("ghost: not installed", r.Out);
        Assert.Equal((true, true), (InGame("one"), InGame("two")));
    }

    [Fact]
    public void Install_with_only_failures_is_an_error()
    {
        Assert.Equal(ExitCodes.Error, Mod("install", "ghost", "spook").Code);
    }

    [Fact]
    public void Install_all_skips_what_is_up_to_date_unless_everything_is()
    {
        Assert.Equal(ExitCodes.Ok, Mod("install", "one").Code);

        var first = Mod("install", "--all");
        var again = Mod("install", "--all");

        Assert.True(first.Code == ExitCodes.Ok, first.Err + first.Out);
        Assert.Contains("one: already up to date, skipped", first.Out);
        Assert.Contains("Installed 1 mod", first.Out);
        Assert.True(InGame("two"));
        Assert.Contains("Installed 2 mods", again.Out);
    }

    [Fact]
    public void Install_all_stops_before_anything_when_looks_are_pending()
    {
        Assert.Equal(ExitCodes.Ok, Mod("install", "two").Code);
        SaveLookInGame("two");

        var r = Mod("install", "--all");
        Assert.Equal(ExitCodes.Error, r.Code);
        Assert.Contains("GAME_LOOKS_PENDING", r.Err);
        Assert.False(InGame("one"));

        var brought = Mod("install", "--all", "--bring-in-looks");
        Assert.True(brought.Code == ExitCodes.Ok, brought.Err + brought.Out);
        Assert.True(File.Exists(Path.Combine(_ws, "mods", "two", "materials", "species", "Carcharodontosaurus", "materials.json")));
        Assert.True(InGame("one"));
    }

    [Fact]
    public void Remove_takes_several_ids()
    {
        Assert.Equal(ExitCodes.Ok, Mod("install", "--all").Code);

        var r = Mod("remove", "one", "two");

        Assert.True(r.Code == ExitCodes.Ok, r.Err + r.Out);
        Assert.Contains("Removed 2 mods", r.Out);
        Assert.Equal((false, false), (InGame("one"), InGame("two")));
    }

    [Fact]
    public void Remove_all_keeps_mods_only_in_the_game_unless_asked()
    {
        OnlyInTheGame("old-pack");
        Assert.Equal(ExitCodes.Ok, Mod("install", "one").Code);

        var kept = Mod("remove", "--all");
        Assert.True(kept.Code == ExitCodes.Ok, kept.Err + kept.Out);
        Assert.Contains("old-pack: only in the game, kept", kept.Out);
        Assert.Equal((false, true), (InGame("one"), InGame("old-pack")));

        var all = Mod("remove", "--all", "--include-game-only");
        Assert.True(all.Code == ExitCodes.Ok, all.Err + all.Out);
        Assert.False(InGame("old-pack"));
    }

    [Theory]
    [InlineData("install")]
    [InlineData("remove")]
    public void Ids_or_all_not_both_and_not_neither(string command)
    {
        var conflict = Mod("install", "one", "--bring-in-looks", "--discard-game-looks").Code; // what a refused combination gives today

        Assert.NotEqual(ExitCodes.Ok, conflict);
        Assert.Equal(conflict, Mod(command).Code);
        Assert.Equal(conflict, Mod(command, "one", "--all").Code);
    }
}
