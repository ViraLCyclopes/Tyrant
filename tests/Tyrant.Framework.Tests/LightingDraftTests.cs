using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingDraftTests
{
    [Fact]
    public void Animal_scope_throws() => Assert.Throws<InvalidOperationException>(() => new LightingDraft(LookScope.Animal, null));

    [Fact]
    public void Species_scope_refuses_same_as_species()
    {
        var draft = new LightingDraft(LookScope.Species, null);
        Assert.Throws<InvalidOperationException>(() => draft.SetSameAsSpecies(true));
    }

    [Fact]
    public void SetValue_then_Reset_is_clean()
    {
        var draft = new LightingDraft(LookScope.Skin, new LightingSettings { Translucency = 0.3f });
        Assert.False(draft.IsDirty);
        draft.SetValue("translucency", 0.9f);
        Assert.True(draft.IsDirty);
        Assert.Equal(0.9f, draft.Current.Translucency);
        draft.Reset();
        Assert.False(draft.IsDirty);
        Assert.Equal(0.3f, draft.Current.Translucency);
    }

    [Fact]
    public void IsDirty_follows_saved_text()
    {
        var draft = new LightingDraft(LookScope.Skin, null);
        draft.SetColour(new Rgb(1f, 0.5f, 0f));
        Assert.True(draft.IsDirty);
        draft.MarkSaved();
        Assert.False(draft.IsDirty);
        draft.SetColour(new Rgb(1f, 0.5f, 0f)); // the same colour again
        Assert.False(draft.IsDirty);
        draft.SetFrom(new LightingStart { None = true });
        Assert.True(draft.IsDirty);
    }

    [Fact]
    public void Same_as_species_clears_values_and_from()
    {
        var draft = new LightingDraft(LookScope.Skin, new LightingSettings { From = new LightingStart { Profile = "P" }, FurSheen = 0.2f });
        draft.SetSameAsSpecies(true);
        Assert.True(draft.Current.SameAsSpecies);
        Assert.Null(draft.Current.From);
        Assert.False(draft.Current.HasValues);
        draft.SetValue("furSheen", 0.4f); // editing again leaves Same as species
        Assert.False(draft.Current.SameAsSpecies);
        Assert.Equal(0.4f, draft.Current.FurSheen);
    }

    [Fact]
    public void The_saved_block_is_copied_not_shared()
    {
        var saved = new LightingSettings { Translucency = 0.3f };
        var draft = new LightingDraft(LookScope.Skin, saved);
        draft.SetValue("translucency", 0.5f);
        Assert.Equal(0.3f, saved.Translucency);
    }
}
