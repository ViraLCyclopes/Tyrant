using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingResolverTests
{
    // Made-up presets: no game numbers in tests.
    private static LightingValues TestValues(float translucency) { var v = LightingValues.GameDefaults(); v.Translucency = translucency; return v; }

    private static readonly LightingChoice TestPreset = LightingChoice.Game("P_Test", TestValues(0.3f));
    private static readonly LightingChoice OtherPreset = LightingChoice.Game("P_Other", TestValues(0.6f));

    private static LightingChoice? Preset(string name) => name == "P_Test" ? TestPreset : name == "P_Other" ? OtherPreset : null;

    private static LightingChoice? SpeciesProfile(string id) => id == "Spinosaurus" ? OtherPreset : null;

    private static LightingChoice Resolve(LightingSettings? block, LightingChoice below, List<string>? warnings = null) =>
        LightingResolver.Resolve(block, below, Preset, SpeciesProfile, "Skin \"red\"", warnings ?? new List<string>());

    [Fact]
    public void No_block_is_unchanged() => Assert.Same(LightingChoice.Unchanged, Resolve(null, TestPreset));

    [Fact]
    public void Same_as_species_follows_species() =>
        Assert.Same(LightingChoice.FollowSpecies, Resolve(new LightingSettings { SameAsSpecies = true }, TestPreset));

    [Fact]
    public void Preset_without_values_is_that_game_profile()
    {
        var choice = Resolve(new LightingSettings { From = new LightingStart { Profile = "P_Test" } }, OtherPreset);
        Assert.Equal(LightingChoiceKind.Game, choice.Kind);
        Assert.Equal("P_Test", choice.Profile);
    }

    [Fact]
    public void None_without_values_is_no_profile() =>
        Assert.Equal(LightingChoiceKind.NoProfile, Resolve(new LightingSettings { From = new LightingStart { None = true } }, TestPreset).Kind);

    [Fact]
    public void Like_species_takes_that_species_choice() =>
        Assert.Equal("P_Other", Resolve(new LightingSettings { From = new LightingStart { Species = "Spinosaurus" } }, TestPreset).Profile);

    [Fact]
    public void Values_over_a_preset_are_custom()
    {
        var choice = Resolve(new LightingSettings { From = new LightingStart { Profile = "P_Test" }, FurSheen = 0.5f }, OtherPreset);
        Assert.Equal(LightingChoiceKind.Custom, choice.Kind);
        Assert.Equal(0.3f, choice.Values!.Translucency);
        Assert.Equal(0.5f, choice.Values.FurSheen);
    }

    [Fact]
    public void Values_over_none_start_from_game_defaults()
    {
        var choice = Resolve(new LightingSettings { From = new LightingStart { None = true }, Translucency = 0.4f }, OtherPreset);
        Assert.Equal(LightingChoiceKind.Custom, choice.Kind);
        Assert.Equal(0.4f, choice.Values!.Translucency);
        Assert.Equal(0.8f, choice.Values.ViewDependency);
    }

    [Fact]
    public void Skin_without_from_starts_from_species_choice()
    {
        var species = LightingChoice.Custom(TestValues(0.7f));
        var choice = Resolve(new LightingSettings { FurSheen = 1f }, species);
        Assert.Equal(0.7f, choice.Values!.Translucency);
        Assert.Equal(1f, choice.Values.FurSheen);
    }

    [Fact]
    public void Values_over_an_unchanged_below_start_from_game_defaults()
    {
        var choice = Resolve(new LightingSettings { Translucency = 0.2f }, LightingChoice.Unchanged);
        Assert.Equal(LightingChoiceKind.Custom, choice.Kind);
        Assert.Equal(1f, choice.Values!.SheenIntensity);
    }

    [Fact]
    public void Unknown_preset_warns_and_keeps_unchanged()
    {
        var warnings = new List<string>();
        var choice = Resolve(new LightingSettings { From = new LightingStart { Profile = "P_Gone" }, Translucency = 1f }, TestPreset, warnings);
        Assert.Same(LightingChoice.Unchanged, choice);
        Assert.Equal("Skin \"red\": the game has no lighting preset \"P_Gone\"; it keeps the game's own lighting.", Assert.Single(warnings));
    }

    [Fact]
    public void Unknown_species_warns_and_keeps_unchanged()
    {
        var warnings = new List<string>();
        Assert.Same(LightingChoice.Unchanged, Resolve(new LightingSettings { From = new LightingStart { Species = "Nope" } }, TestPreset, warnings));
        Assert.Contains("Nope", Assert.Single(warnings));
    }

    [Fact]
    public void Count_counts_distinct_game_names_and_custom_keys()
    {
        var assigned = new[]
        {
            TestPreset, LightingChoice.Game("P_Test", TestValues(0.3f)), OtherPreset,
            LightingChoice.Custom(TestValues(0.1f)), LightingChoice.Custom(TestValues(0.1f)), LightingChoice.Custom(TestValues(0.2f)),
            LightingChoice.NoProfile, LightingChoice.Unchanged, LightingChoice.FollowSpecies,
        };
        Assert.Equal(4, LightingSlots.Count(assigned));
    }

    [Fact]
    public void Warning_null_at_15_names_owners_at_16()
    {
        Assert.Null(LightingSlots.Warning(15, new[] { "a" }));
        var warning = LightingSlots.Warning(16, new[] { "Skin red", "Species Titanoboa" })!;
        Assert.Contains("16", warning);
        Assert.Contains("15", warning);
        Assert.Contains("Skin red", warning);
        Assert.Contains("Species Titanoboa", warning);
    }

    [Fact]
    public void InUse_counts_the_game_table_and_profiles_not_in_it_yet()
    {
        object a = new(), b = new(), c = new();
        var table = new object?[16];
        table[1] = a;
        table[2] = b; // a slot the game keeps though nothing wears it now
        Assert.Equal(3, LightingSlots.InUse(table, new[] { a, c, c }));
        Assert.Equal(0, LightingSlots.InUse(new object?[16], Array.Empty<object>()));
        var full = new object?[16];
        for (var i = 1; i < 16; i++) full[i] = new object();
        Assert.Equal(15, LightingSlots.InUse(full, Array.Empty<object>()));
    }

    [Fact]
    public void Line_text() => Assert.Equal("Lighting slots: 9 of 15 in use", LightingSlots.Line(9));
}
