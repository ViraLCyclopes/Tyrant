using Tyrant.Cli;
using Tyrant.Core.Dumping;
using Tyrant.Core.Tests;
using Tyrant.Dumper.Serialization;

namespace Tyrant.Cli.Tests;

public class ModLightingCommandTests
{
    private static (int Code, string Out, string Err) Run(params string[] args)
    {
        var (oldOut, oldErr) = (Console.Out, Console.Error);
        var (o, e) = (new StringWriter(), new StringWriter());
        Console.SetOut(o);
        Console.SetError(e);
        try { return (CliApp.Run(args), o.ToString(), e.ToString()); }
        finally { Console.SetOut(oldOut); Console.SetError(oldErr); }
    }

    private static string Workspace(FakeGame game, bool withLighting)
    {
        var ws = Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"), "ws");
        var init = Run("workspace", "init", ws, "--game", game.Root);
        Assert.True(init.Code == ExitCodes.Ok, init.Out + init.Err);
        Assert.Equal(ExitCodes.Ok, Run("mod", "new", "glow-pack", "--name", "Glow pack", "-w", ws).Code);
        var objects = new DumpResult();
        objects.Objects.Add(new DumpObject(typeof(object), new EngineObjectInfo("PrehistoricKingdom.AnimalData", "Alpha", 1), """{"speciesID":"Alpha"}"""));
        if (withLighting)
            objects.Objects.Add(new DumpObject(typeof(object), new EngineObjectInfo("PrehistoricKingdom.AnimalLightingProfile", "AnimalLighting_TestGlow", 2),
                """{"furSheen":0,"sheenIntensity":1,"sheenSharpness":0.6,"translucency":0.3,"viewDependency":0.8,"translucencyColor":{"r":1,"g":1,"b":1,"a":1}}"""));
        DumpWriter.Write(Path.Combine(ws, "data"), objects, [], new DumpManifest { RequestId = "r1", BuildGuid = "b" });
        return ws;
    }

    [Fact]
    public void Set_values_then_show_prints_them_and_clear_removes()
    {
        using var game = new FakeGame();
        var ws = Workspace(game, true);
        var set = Run("mod", "lighting", "glow-pack", "--species", "Alpha", "--from", "AnimalLighting_TestGlow", "--translucency", "0.7", "--translucency-color", "#ff8800", "-w", ws);
        Assert.True(set.Code == ExitCodes.Ok, set.Err);
        var more = Run("mod", "lighting", "glow-pack", "--species", "Alpha", "--fur-sheen", "0.5", "-w", ws); // merges into the block
        Assert.True(more.Code == ExitCodes.Ok, more.Err);

        var show = Run("mod", "lighting", "glow-pack", "--species", "Alpha", "-w", ws);
        Assert.Equal(ExitCodes.Ok, show.Code);
        Assert.Contains("AnimalLighting_TestGlow", show.Out);
        Assert.Contains("0.7", show.Out);
        Assert.Contains("0.5", show.Out);
        Assert.Contains("#ff8800", show.Out);

        Assert.Equal(ExitCodes.Ok, Run("mod", "lighting", "glow-pack", "--species", "Alpha", "--clear", "-w", ws).Code);
        Assert.Contains("no lighting", Run("mod", "lighting", "glow-pack", "--species", "Alpha", "-w", ws).Out);
    }

    [Fact]
    public void Same_as_species_is_for_skins_only()
    {
        using var game = new FakeGame();
        var ws = Workspace(game, true);
        var r = Run("mod", "lighting", "glow-pack", "--species", "Alpha", "--same-as-species", "-w", ws);
        Assert.NotEqual(ExitCodes.Ok, r.Code);
        Assert.Contains("Same as species", r.Out + r.Err);
    }

    [Fact]
    public void An_out_of_range_value_names_the_range()
    {
        using var game = new FakeGame();
        var ws = Workspace(game, true);
        var r = Run("mod", "lighting", "glow-pack", "--species", "Alpha", "--sheen-intensity", "9", "-w", ws);
        Assert.NotEqual(ExitCodes.Ok, r.Code);
        Assert.Contains("from 0 to 8", r.Out + r.Err);
    }

    [Fact]
    public void Presets_lists_the_game_profiles_or_says_the_dump_has_none()
    {
        using var game = new FakeGame();
        var with = Run("mod", "lighting", "glow-pack", "--presets", "-w", Workspace(game, true));
        Assert.Equal(ExitCodes.Ok, with.Code);
        Assert.Contains("Test glow (AnimalLighting_TestGlow)", with.Out);

        var without = Run("mod", "lighting", "glow-pack", "--presets", "-w", Workspace(game, false));
        Assert.Contains("Your game data is from before the December 2026 update and has no lighting presets", without.Out + without.Err);
    }
}
