using Tyrant.Core.Dumping;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Core.Mods;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Tests;

public class ModLightingTests
{
    static readonly MaterialOwner Blue = new(MaterialOwnerKind.Skin, "blue", null, null);
    static readonly MaterialOwner Titan = new(MaterialOwnerKind.Species, null, "Titanoboa", null);
    static readonly MaterialOwner Albino = new(MaterialOwnerKind.VanillaSkin, null, "Titanoboa", "Albino");

    [Fact]
    public void SetLighting_round_trips_for_each_owner_and_removes()
    {
        var (game, ws, mod) = ModEditTests.Setup();
        using var _ = game;
        mod = ModEditTests.WithSkins(ws, mod);

        mod.SetLighting(Blue, "\"species\"");
        mod.SetLighting(Titan, """{"from":"P_TestGlow","translucency":0.5}""");
        mod.SetLighting(Albino, """{"from":"none"}""");
        var reopened = ModProject.Open(ws, mod.Id);
        Assert.True(reopened.LightingOf(Blue)!.SameAsSpecies);
        Assert.Equal(0.5f, reopened.LightingOf(Titan with { Species = "titanoboa" })!.Translucency);
        Assert.True(reopened.LightingOf(Albino)!.From!.None);

        reopened.SetLighting(Titan, "{}");
        reopened.SetLighting(Albino, null);
        reopened = ModProject.Open(ws, mod.Id);
        Assert.Null(reopened.LightingOf(Titan));
        Assert.Null(reopened.LightingOf(Albino));
    }

    [Fact]
    public void SetLighting_refuses_bad_blocks_and_changes_nothing()
    {
        var (game, ws, mod) = ModEditTests.Setup();
        using var _ = game;
        mod = ModEditTests.WithSkins(ws, mod);
        var ex = Assert.Throws<TyrantException>(() => mod.SetLighting(Titan, "\"species\""));
        Assert.Equal(TyrantErrorCode.ModInvalid, ex.Code);
        Assert.StartsWith("The lighting of 'Titanoboa' cannot be saved: ", ex.Message);
        Assert.Equal(TyrantErrorCode.ModInvalid, Assert.Throws<TyrantException>(() => mod.SetLighting(Blue, "{not json")).Code);
        Assert.Null(mod.LightingOf(Titan));
    }

    [Fact]
    public void SetSkinMaterials_keeps_lighting()
    {
        var (game, ws, mod) = ModEditTests.Setup();
        using var _ = game;
        mod = ModEditTests.WithSkins(ws, mod);
        mod.SetLighting(Blue, """{"translucency":0.4}""");
        mod.SetSkinMaterials("blue", """{"Titanoboa":{"iridescence":{"strength":0.3}}}""");
        mod.SetSkinMaterials("blue", null);
        Assert.Equal(0.4f, ModProject.Open(ws, mod.Id).LightingOf(Blue)!.Translucency);
    }

    static ModManifest Manifest(string id) => ModManifest.Parse("{ \"format\": 1, \"id\": \"" + id + "\" }");

    static LightingValues Custom(float t) { var v = LightingValues.GameDefaults(); v.Translucency = t; return v; }

    [Fact]
    public void SlotUse_counts_game_this_mod_and_other_mods()
    {
        var catalog = LightingCatalog.Load(LightingCatalogTests.Setup(true));
        var mine = Manifest("mine-mod");
        mine.SpeciesLighting["Titanoboa"] = new LightingSettings { Translucency = 0.9f };
        // Dodo has no profile of its own: starting from Titanoboa's preset gives the same final values, so one slot.
        mine.SpeciesLighting["Dodo"] = new LightingSettings { From = new LightingStart { Profile = "P_TestGlow" }, Translucency = 0.9f };
        mine.SpeciesLighting["Spinosaurus"] = new LightingSettings { From = new LightingStart { Profile = "P_TestGlow" } }; // a preset: no new slot
        var other = Manifest("other-mod");
        other.SpeciesLighting["Titanoboa"] = new LightingSettings { Translucency = 0.1f };
        other.SpeciesLighting["Dodo"] = new LightingSettings { From = new LightingStart { Profile = "P_TestGlow" }, Translucency = 0.9f, FurSheen = 0f }; // the same final values as mine
        var use = ModProject.SlotUse(catalog, mine, [other]);
        Assert.Equal(2, use.Game);
        Assert.Equal(1, use.ThisMod);
        Assert.Equal(1, use.OtherMods);
        Assert.Equal(4, use.Used);
    }

    static ModCheckResult Check(ModProject mod, LightingCatalogData catalog) => new ModChecker(_ => (4, 4)).Check(mod, null, lighting: catalog);

    [Fact]
    public void Check_warns_for_an_unknown_preset()
    {
        var (game, ws, mod) = ModEditTests.Setup();
        using var _ = game;
        mod.SetLighting(Titan, """{"from":"P_Gone"}""");
        var catalog = LightingCatalog.Load(LightingCatalogTests.Setup(true));
        Assert.Contains("Species \"Titanoboa\": lighting starts from \"P_Gone\", which the game data does not have.", Check(mod, catalog).Warnings);
        // Without lighting in the dump there is nothing to compare with: no warning.
        Assert.DoesNotContain(Check(mod, LightingCatalog.Load(LightingCatalogTests.Setup(false))).Warnings, w => w.Contains("P_Gone"));
    }

    [Fact]
    public void Check_warns_when_the_mod_needs_more_than_15_slots()
    {
        var (game, ws, mod) = ModEditTests.Setup();
        using var _ = game;
        for (var i = 0; i < 14; i++) mod.SetLighting(new MaterialOwner(MaterialOwnerKind.Species, null, "Sp" + i, null), "{\"translucency\":" + ((i + 1) / 20f).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
        var catalog = LightingCatalog.Load(LightingCatalogTests.Setup(true));
        Assert.Contains("Lighting: this mod needs 14 slot(s); with the game's 2 that is more than the 15 the game has.", Check(mod, catalog).Warnings);
    }

    [Fact]
    public void Lighting_clash_shows_in_the_installed_mods_list()
    {
        var game = new FakeGame();
        using var _ = game;
        var install = new GameInstall(game.Root, null);
        var root = ModLoaderInstaller.ModsDir(install);
        foreach (var (id, t) in new[] { ("aaa-mod", 0.2), ("bbb-mod", 0.3) })
        {
            var dir = Path.Combine(root, id);
            Directory.CreateDirectory(Path.Combine(dir, "materials", "species", "Titanoboa"));
            File.WriteAllText(Path.Combine(dir, ModManifest.FileName), "{ \"format\": 1, \"id\": \"" + id + "\", \"name\": \"" + id + "\", \"version\": \"1.0.0\" }");
            File.WriteAllText(Path.Combine(dir, "materials", "species", "Titanoboa", "materials.json"),
                "{ \"format\": 1, \"species\": \"Titanoboa\", \"lighting\": { \"translucency\": " + t.ToString(System.Globalization.CultureInfo.InvariantCulture) + " } }");
        }
        var mods = new GameMods().List(install);
        var loser = mods.Single(m => m.Id == "aaa-mod");
        Assert.Contains(loser.Clashes!, c => c.Contains("lighting") && c.Contains("bbb-mod"));
        Assert.Equal(2, new GameMods().EnabledInLoadOrder(install).Count);
    }
}
