using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class SkinsManifestTests
{
    private const string WithSkins = """
        {
          "format": 1,
          "id": "red-spot-carcharo",
          "skins": [
            {
              "id": "red-spot",
              "species": "Carcharodontosaurus",
              "name": "Red spot",
              "base": "Alt 1",
              "thumbnail": "skins/red-spot/thumbnail.png",
              "male": { "diffuse": "skins/red-spot/male_D.png", "Normal": "skins/red-spot/male_N.png" },
              "female": { "diffuse": "skins/red-spot/female_D.png" }
            },
            { "id": "male-only", "species": "Carcharodontosaurus", "male": { "infantDiffuse": "skins/m/infant_D.png" } }
          ]
        }
        """;

    [Fact]
    public void Reads_skins_with_canonical_slot_names_and_defaults()
    {
        var m = ModManifest.Parse(WithSkins);

        var red = m.Skins[0];
        Assert.Equal(("red-spot", "Carcharodontosaurus", "Red spot", "Alt 1", "skins/red-spot/thumbnail.png"), (red.Id, red.Species, red.Name, red.Base, red.Thumbnail));
        Assert.Equal("skins/red-spot/male_N.png", red.Male!["normal"]); // "Normal" read as the canonical "normal"
        Assert.Equal("skins/red-spot/female_D.png", red.Female!["diffuse"]);
        var maleOnly = m.Skins[1];
        Assert.Equal(("male-only", "0", null as object), (maleOnly.Name, maleOnly.Base, (object?)maleOnly.Female));
        Assert.Equal("red-spot-carcharo/red-spot", red.Key(m.Id));
    }

    [Theory]
    [InlineData("""{ "id": "x", "species": "S", "male": { "diffuse": "a.png" } }""", "\"id\"")]
    [InlineData("""{ "id": "ok-id", "male": { "diffuse": "a.png" } }""", "\"species\"")]
    [InlineData("""{ "id": "ok-id", "species": "S" }""", "\"male\" or \"female\"")]
    [InlineData("""{ "id": "ok-id", "species": "S", "male": { "colour": "a.png" } }""", "unknown slot \"colour\"")]
    [InlineData("""{ "id": "ok-id", "species": "S", "male": { "diffuse": 3 } }""", "file path")]
    public void Skin_problems_are_explained(string skin, string expected)
    {
        var ex = Assert.Throws<ManifestException>(() => ModManifest.Parse($$"""{ "format": 1, "id": "mod-id", "skins": [ {{skin}} ] }"""));

        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Two_skins_with_one_id_are_refused()
    {
        var skin = """{ "id": "same", "species": "S", "male": { "diffuse": "a.png" } }""";

        var ex = Assert.Throws<ManifestException>(() => ModManifest.Parse($$"""{ "format": 1, "id": "mod-id", "skins": [ {{skin}}, {{skin}} ] }"""));

        Assert.Contains("same", ex.Message);
    }

    [Fact]
    public void Written_skins_read_back_the_same()
    {
        var m = ModManifest.Parse(WithSkins);

        Assert.Equal(m.ToJson(), ModManifest.Parse(m.ToJson()).ToJson());
    }

    [Fact]
    public void Slots_map_to_the_shader_properties_and_kinds()
    {
        Assert.Equal(10, SkinSlotNames.All.Count);
        Assert.Equal(("_AdultDiffuse", SlotKind.Color), (SkinSlotNames.Property("diffuse"), SkinSlotNames.KindOf("diffuse")));
        Assert.Equal(("_InfantNormal", SlotKind.Normal), (SkinSlotNames.Property("infantNormal"), SkinSlotNames.KindOf("infantNormal")));
        Assert.Equal(("_AdultPatternMask", SlotKind.Data), (SkinSlotNames.Property("pattern"), SkinSlotNames.KindOf("pattern")));
        // The game's own: colours and pattern maps are sRGB images, normal, extra and fur maps are not.
        Assert.Equal(new[] { "diffuse", "pattern", "infantDiffuse", "infantPattern" }, SkinSlotNames.All.Where(SkinSlotNames.IsSrgb));
        Assert.Equal("_InfantFurMask", SkinSlotNames.Property("infantFur"));
        Assert.Equal("_InfantExtraMap", SkinSlotNames.Property("infantExtra"));
        Assert.Null(SkinSlotNames.Canonical("colour"));
    }

    [Fact]
    public void The_framework_version_is_0_2_4()
    {
        Assert.Equal("0.2.4", FrameworkInfo.Version);
    }

    private const string OneBadSkin = """
        { "format": 1, "id": "mod-id", "skins": [
          { "id": "good", "species": "S", "male": { "diffuse": "a.png" } },
          { "id": "bad", "species": "S", "male": { "colour": "b.png" } },
          { "id": "also-good", "species": "S", "female": { "diffuse": "c.png" } } ] }
        """;

    [Fact]
    public void In_game_a_bad_skin_is_skipped_and_the_rest_of_the_mod_loads()
    {
        var skipped = new List<string>();

        var m = ModManifest.Parse(OneBadSkin, skipped);

        Assert.Equal(["good", "also-good"], m.Skins.Select(s => s.Id));
        Assert.Contains("colour", Assert.Single(skipped));
        Assert.Throws<ManifestException>(() => ModManifest.Parse(OneBadSkin)); // Tyrant's Check stays strict
    }

    [Fact]
    public void A_skins_group_is_read_trimmed_and_cut_and_written_back()
    {
        var json = """
            { "format": 1, "id": "red-spot-carcharo", "skins": [
              { "id": "red-spot", "species": "Carcharodontosaurus", "group": "  Jurassic Park ", "male": { "diffuse": "a.png" } },
              { "id": "blank", "species": "Carcharodontosaurus", "group": " ", "male": { "diffuse": "b.png" } },
              { "id": "long", "species": "Carcharodontosaurus", "group": "LONG", "male": { "diffuse": "c.png" } },
              { "id": "number", "species": "Carcharodontosaurus", "group": 3, "male": { "diffuse": "d.png" } } ] }
            """.Replace("\"LONG\"", "\"" + new string('x', 80) + "\"");

        var m = ModManifest.Parse(json);

        Assert.Equal(["Jurassic Park", null, new string('x', 64), null], m.Skins.Select(s => s.Group));
        Assert.Equal("Jurassic Park", ModManifest.Parse(m.ToJson()).Skins[0].Group);
        Assert.DoesNotContain("\"group\"", ModManifest.Parse(WithSkins).ToJson()); // no group: no key
    }
}
