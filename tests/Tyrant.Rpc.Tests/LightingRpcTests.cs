using System.Text.Json;
using Tyrant.Core.Tests;
using static Tyrant.Rpc.Tests.ModEditorMethodsTests;

namespace Tyrant.Rpc.Tests;

public class LightingRpcTests
{
    [Fact]
    public async Task Set_lighting_round_trips_through_the_detail_for_each_owner()
    {
        using var game = new FakeGame();
        var (h, _, _) = await WithSkinAndPrefab(game);

        var detail = await h.Call("mods.get", new { id = "red-spot" });
        detail = await h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), skin = "blue", lighting = "\"species\"" });
        Assert.Equal("\"species\"", detail.GetProperty("skins")[0].GetProperty("lightingJson").GetString());

        detail = await h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), species = "Carcharodontosaurus", lighting = "{\"translucency\":0.5}" });
        var species = detail.GetProperty("speciesLighting")[0];
        Assert.Equal("Carcharodontosaurus", species.GetProperty("species").GetString());
        Assert.Contains("\"translucency\": 0.5", species.GetProperty("lightingJson").GetString());

        detail = await h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), vanillaSkin = "Carcharodontosaurus/Alt 1", lighting = "{\"from\":\"none\"}" });
        var vanilla = detail.GetProperty("vanillaSkinLighting")[0];
        Assert.Equal("Alt 1", vanilla.GetProperty("skin").GetString());

        detail = await h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), species = "Carcharodontosaurus", lighting = (string?)null });
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("speciesLighting").ValueKind);
    }

    [Fact]
    public async Task Set_lighting_needs_exactly_one_target()
    {
        using var game = new FakeGame();
        var (h, _, _) = await WithSkinAndPrefab(game);
        var detail = await h.Call("mods.get", new { id = "red-spot" });
        var both = await Assert.ThrowsAnyAsync<Exception>(() =>
            h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), skin = "blue", species = "Carcharodontosaurus", lighting = "{}" }));
        Assert.Contains("Give a skin, a species or a vanilla skin, only one.", both.Message);
    }

    [Fact]
    public async Task Lighting_info_without_lighting_in_the_dump_says_so_and_counts_slots()
    {
        using var game = new FakeGame();
        var (h, _, _) = await WithSkinAndPrefab(game);
        var detail = await h.Call("mods.get", new { id = "red-spot" });
        await h.Call("mods.setLighting", new { id = "red-spot", revision = Rev(detail), species = "Carcharodontosaurus", lighting = "{\"translucency\":0.5}" });

        var info = await h.Call("mods.lightingInfo", new { id = "red-spot", skin = "blue" });
        Assert.Equal("Your game data is from before the December 2026 update and has no lighting presets: on the Workspace tab click Run data dump. You can still set your own values.",
            info.GetProperty("problem").GetString());
        Assert.Equal(0, info.GetProperty("presets").GetArrayLength());
        Assert.Equal(1, info.GetProperty("slotsThisMod").GetInt32());
        Assert.Equal(0, info.GetProperty("slotsGame").GetInt32());
        Assert.Equal("species", info.GetProperty("inheritedFrom").GetString());
        Assert.Contains("\"translucency\": 0.5", info.GetProperty("inheritedValuesJson").GetString());
    }
}
