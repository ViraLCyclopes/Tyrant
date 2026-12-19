using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingSettingsTests
{
    static LightingSettings? Parse(string json, bool skinLevel = true) => LightingJson.Parse(Json.Parse(json), "Skin \"red\"", skinLevel);

    static string Write(LightingSettings? s) => Json.Write(LightingJson.ToJson(s));

    [Fact]
    public void Parse_reads_from_profile_none_species_and_values()
    {
        var s = Parse("{\"from\":\"AnimalLighting_Skin\",\"translucency\":0.6,\"translucencyColor\":\"#ff9a7a\"}")!;
        Assert.Equal("AnimalLighting_Skin", s.From!.Profile);
        Assert.Equal(0.6f, s.Translucency);
        Assert.Equal("#ff9a7a", s.TranslucencyColor!.Value.ToString());
        Assert.True(s.HasValues);

        Assert.True(Parse("{\"from\":\"none\"}")!.From!.None);
        Assert.Equal("Spinosaurus", Parse("{\"from\":{\"species\":\"Spinosaurus\"}}")!.From!.Species);
        Assert.False(Parse("{\"from\":\"none\"}")!.HasValues);
    }

    [Fact]
    public void Parse_species_string_is_skin_level_only()
    {
        Assert.True(Parse("\"species\"")!.SameAsSpecies);
        var ex = Assert.Throws<ManifestException>(() => Parse("\"species\"", skinLevel: false));
        Assert.Contains("Skin \"red\"", ex.Message);
    }

    [Theory]
    [InlineData("{\"sheenIntensity\":9}", "sheenIntensity")]
    [InlineData("{\"translucency\":-0.1}", "translucency")]
    [InlineData("{\"glow\":1}", "glow")]
    [InlineData("{\"translucencyColor\":\"red\"}", "translucencyColor")]
    [InlineData("{\"from\":3}", "from")]
    [InlineData("{\"from\":{\"species\":\"\"}}", "from")]
    [InlineData("7", "lighting")]
    public void Parse_refuses_out_of_range_unknown_keys_and_bad_values(string json, string key)
    {
        var ex = Assert.Throws<ManifestException>(() => Parse(json));
        Assert.Contains("Skin \"red\"", ex.Message);
        Assert.Contains(key, ex.Message);
    }

    [Fact]
    public void Parse_null_or_absent_is_null() => Assert.Null(LightingJson.Parse(null, "x", true));

    [Theory]
    [InlineData("{\"from\":\"AnimalLighting_Skin\",\"translucency\":0.6,\"translucencyColor\":\"#ff9a7a\"}")]
    [InlineData("{\"from\":\"none\"}")]
    [InlineData("{\"from\":{\"species\":\"Spinosaurus\"},\"furSheen\":0.5,\"sheenIntensity\":8,\"sheenSharpness\":0,\"viewDependency\":1}")]
    [InlineData("\"species\"")]
    public void ToJson_round_trips(string json)
    {
        var once = Write(Parse(json));
        Assert.Equal(once, Write(Parse(once)));
        Assert.Equal(Json.Write(Json.Parse(json)), once);
    }

    [Fact]
    public void ToJson_of_empty_is_null()
    {
        Assert.Null(LightingJson.ToJson(new LightingSettings()));
        Assert.Null(LightingJson.ToJson(null));
        Assert.True(new LightingSettings().IsEmpty);
    }

    [Fact]
    public void ApplyTo_overlays_given_values_only()
    {
        var start = LightingValues.GameDefaults();
        var result = new LightingSettings { Translucency = 0.4f }.ApplyTo(start);
        Assert.Equal(0.4f, result.Translucency);
        Assert.Equal(0.8f, result.ViewDependency);
        Assert.Equal(1f, result.SheenIntensity);
        Assert.Equal(0f, start.Translucency); // the start is not changed
        Assert.Equal(LightingValues.GameDefaults().Key(), LightingValues.GameDefaults().Key());
        Assert.NotEqual(start.Key(), result.Key());
        Assert.Equal(result.Key(), result.Copy().Key());
    }

    [Fact]
    public void Get_and_Set_by_key()
    {
        var s = new LightingSettings();
        s.Set("sheenSharpness", 0.2f);
        Assert.Equal(0.2f, s.Get("sheenSharpness"));
        s.Set("sheenSharpness", null);
        Assert.True(s.IsEmpty);
        Assert.Throws<ArgumentException>(() => s.Set("glow", 1));
    }

    [Fact]
    public void Numbers_have_the_global_ranges()
    {
        Assert.Equal(new[] { "furSheen", "sheenIntensity", "sheenSharpness", "translucency", "viewDependency" }, LightingFields.Numbers.Select(f => f.Key));
        Assert.Equal(new[] { 1f, 8f, 1f, 1f, 1f }, LightingFields.Numbers.Select(f => f.Max));
        Assert.All(LightingFields.Numbers, f => Assert.Equal(0f, f.Min));
        Assert.Equal(new[] { 0f, 1f, 0.6f, 0f, 0.8f }, LightingFields.Numbers.Select(f => f.Default));
        Assert.Equal("#ffffff", LightingValues.GameDefaults().TranslucencyColor.ToString());
        Assert.Equal("How much light shows through the animal when it is backlit, with a softer light wrap.", LightingFields.Numbers.Single(f => f.Key == "translucency").Info);
        Assert.Equal("translucencyColor", LightingFields.ColourKey);
    }
}
