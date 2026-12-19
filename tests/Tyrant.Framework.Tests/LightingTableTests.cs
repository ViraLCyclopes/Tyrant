using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingTableTests
{
    private static ModManifest Manifest(string id) => ModManifest.Parse(
        "{ \"format\": 1, \"id\": \"" + id + "\", \"skins\": [ { \"id\": \"red\", \"species\": \"Titanoboa\", \"male\": { \"diffuse\": \"a.png\" } } ] }");

    private static LoadedMod Mod(ModManifest manifest) => new(manifest, "C:/mods/" + manifest.Id);

    [Fact]
    public void Later_mod_wins_whole_block_and_reports_override()
    {
        var first = Manifest("first");
        first.SpeciesLighting["Titanoboa"] = new LightingSettings { Translucency = 0.2f, FurSheen = 0.5f };
        var second = Manifest("second");
        second.SpeciesLighting["Titanoboa"] = new LightingSettings { Translucency = 0.9f };
        var table = LightingTable.Build(new[] { Mod(first), Mod(second) }, out var messages);

        var won = table.Species("Titanoboa")!;
        Assert.Equal(0.9f, won.Translucency);
        Assert.Null(won.FurSheen); // the whole block, not merged
        Assert.Equal("Titanoboa: 'second' sets its lighting, overriding 'first' (the later mod in the load order wins).", Assert.Single(messages));
    }

    [Fact]
    public void Species_and_vanilla_keys_match_any_case_skins_by_mod_key()
    {
        var mod = Manifest("mmm");
        mod.SpeciesLighting["titanoboa"] = new LightingSettings { Translucency = 0.1f };
        mod.VanillaSkinLighting["Titanoboa/Albino"] = new LightingSettings { Translucency = 0.2f };
        mod.Skins[0].Lighting = new LightingSettings { SameAsSpecies = true };
        var table = LightingTable.Build(new[] { Mod(mod) }, out var messages);

        Assert.Empty(messages);
        Assert.True(table.HasAny);
        Assert.Equal(0.1f, table.Species("TITANOBOA")!.Translucency);
        Assert.Equal(0.2f, table.VanillaSkin("titanoboa", "albino")!.Translucency);
        Assert.True(table.Skin("mmm/red")!.SameAsSpecies);
        Assert.Null(table.Skin("other/red"));
        Assert.Equal(3, table.All.Count());
    }

    [Fact]
    public void Empty_blocks_are_left_out()
    {
        var mod = Manifest("mmm");
        mod.SpeciesLighting["Titanoboa"] = new LightingSettings();
        var table = LightingTable.Build(new[] { Mod(mod) }, out _);
        Assert.False(table.HasAny);
        Assert.Null(table.Species("Titanoboa"));
    }

    [Fact]
    public void Clashes_lists_the_loser()
    {
        var first = Manifest("first");
        first.VanillaSkinLighting["Titanoboa/Albino"] = new LightingSettings { Translucency = 0.2f };
        var second = Manifest("second");
        second.VanillaSkinLighting["titanoboa/albino"] = new LightingSettings { Translucency = 0.3f };
        var clash = Assert.Single(LightingTable.Clashes(new[] { ("first", first), ("second", second) }));
        Assert.Equal("first", clash.Loser);
        Assert.Equal("second", clash.Winner);
        Assert.Equal("lighting", clash.Material);
    }
}
