using Tyrant.Core.Install;
using Tyrant.Core.Mods;
using Tyrant.Core.Workspaces;
using Tyrant.Dumper.Serialization;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Tests;

public class LightingCatalogTests
{
    const string ProfileType = "PrehistoricKingdom.AnimalLightingProfile";

    // Made-up profiles: no game numbers in tests.
    static string F(float x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture);

    static string Profile(float translucency, float sheen) =>
        $$$"""{"furSheen":{{{F(sheen)}}},"sheenIntensity":2,"sheenSharpness":0.5,"translucency":{{{F(translucency)}}},"viewDependency":0.7,"translucencyColor":{"r":1,"g":0.5,"b":0,"a":1}}""";

    static string Ref(string name, int id) => $$$"""{"$ref":{"type":"{{{ProfileType}}}","name":"{{{name}}}","id":{{{id}}}}}""";

    internal static Workspace Setup(bool withLighting)
    {
        var game = new FakeGame();
        var ws = Workspace.Create(Path.Combine(TestTemp.Root, Guid.NewGuid().ToString("N"), "ws"), new GameInstall(game.Root, null));
        var result = new DumpResult();
        void Add(string type, string name, long id, string json) => result.Objects.Add(new DumpObject(typeof(object), new EngineObjectInfo(type, name, id), json));
        if (withLighting)
        {
            Add(ProfileType, "P_TestGlow", 1, Profile(0.3f, 0f));
            Add(ProfileType, "P_TestShortPelt", 2, Profile(0f, 0.6f));
            Add("PrehistoricKingdom.AnimalData", "Titanoboa", 3, $$"""{"speciesID":"Titanoboa","lightingProfile":{{Ref("P_TestGlow", 1)}},"skinsData":[{"lightingProfile":null}]}""");
            Add("PrehistoricKingdom.AnimalData", "Spinosaurus", 4, $$"""{"speciesID":"Spinosaurus","lightingProfile":{{Ref("P_TestShortPelt", 2)}}}""");
            Add("PrehistoricKingdom.AnimalData", "Dodo", 5, """{"speciesID":"Dodo","lightingProfile":null}""");
        }
        else Add("PrehistoricKingdom.AnimalData", "Titanoboa", 3, """{"speciesID":"Titanoboa"}""");
        DumpWriter.Write(ws.DataDir, result, [], new DumpManifest { RequestId = "r" });
        return ws;
    }

    [Fact]
    public void Load_lists_presets_with_values_plain_names_and_users()
    {
        var data = LightingCatalog.Load(Setup(true));
        Assert.True(data.HasLighting);
        Assert.Equal(["P_TestGlow", "P_TestShortPelt"], data.Presets.Select(p => p.Asset));
        var glow = data.Presets[0];
        Assert.Equal(0.3f, glow.Values.Translucency);
        Assert.Equal(2f, glow.Values.SheenIntensity);
        Assert.Equal("#ff8000", glow.Values.TranslucencyColor.ToString());
        Assert.Equal(["Titanoboa"], glow.UsedBy);
        Assert.Equal("P_TestGlow", data.SpeciesProfile["titanoboa"]);
        Assert.Null(data.SpeciesProfile["Dodo"]);
    }

    [Fact]
    public void No_lighting_type_gives_HasLighting_false()
    {
        var data = LightingCatalog.Load(Setup(false));
        Assert.False(data.HasLighting);
        Assert.Empty(data.Presets);
    }

    [Fact]
    public void PlainName_drops_the_prefix_and_splits_words()
    {
        Assert.Equal("Short pelt", LightingCatalog.PlainName("AnimalLighting_ShortPelt"));
        Assert.Equal("Complex feathers", LightingCatalog.PlainName("AnimalLighting_ComplexFeathers"));
        Assert.Equal("Base", LightingCatalog.PlainName("AnimalLighting_Base"));
    }

    [Fact]
    public void Preset_and_species_choices()
    {
        var data = LightingCatalog.Load(Setup(true));
        Assert.Equal(LightingChoiceKind.Game, LightingCatalog.Preset(data, "P_TestGlow")!.Kind);
        Assert.Null(LightingCatalog.Preset(data, "P_Gone"));
        Assert.Equal("P_TestShortPelt", LightingCatalog.SpeciesChoice(data, "Spinosaurus").Profile);
        Assert.Equal(LightingChoiceKind.NoProfile, LightingCatalog.SpeciesChoice(data, "Dodo").Kind);
    }
}
