using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class GrowthLookTests
{
    [Fact]
    public void Unmodified_and_static_looks_need_no_extra_renderer_writes()
    {
        Assert.False(new GrowthLook(null).WritesBlock);
        var block = new MaterialOverride { Iridescence = new IridescenceSettings { Power = 2 } };
        block.Settings["_Smoothness"] = MaterialValue.OfNumber(0.5f);
        var look = new GrowthLook(block);
        Assert.False(look.WritesBlock);
        Assert.Null(look.Fur);
        Assert.Equal((true, false), look.FromSkin((true, false)));
        Assert.True(AgeLooks.ShowsFur(look.Fur!.Value, 0.5f));
        Assert.False(AgeLooks.ShowsFur(look.Fur.Value, 1));
    }

    [Fact]
    public void Droop_and_zero_baby_strength_still_override_growth()
    {
        var block = new MaterialOverride { Iridescence = new IridescenceSettings { BabyStrength = 0 } };
        var strength = new GrowthLook(block);
        Assert.True(strength.WritesBlock);
        Assert.Same(block.Iridescence, strength.Strength);
        block.Iridescence = null;
        block.Settings["_DroopDirection"] = MaterialValue.OfVector(2, -5, 1);
        var droop = new GrowthLook(block);
        Assert.True(droop.WritesBlock);
        Assert.Equal(new float[] { 2, -5, 1, 0 }, droop.Droop);
    }

    [Fact]
    public void Explicit_fur_age_overrides_skin_masks_and_does_not_require_a_texture_read()
    {
        var block = new MaterialOverride { Fur = new FurMasks { Age = FurAge.Adults, Grow = true } };
        var look = new GrowthLook(block);
        Assert.Equal((false, true), look.Fur!.Value);
        Assert.Equal((false, true), look.FromSkin((true, false)));
        Assert.False(look.WritesBlock);
    }
}
