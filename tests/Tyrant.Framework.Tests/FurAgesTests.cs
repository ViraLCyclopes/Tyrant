using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

/// <summary>Which ages need the costly tessellated fur shader: only those that show fur, as the game does for its own skins.</summary>
public class FurAgesTests
{
    [Theory]
    [InlineData(true, false, 0f, true)]    // baby fluff on a hatchling
    [InlineData(true, false, 0.5f, true)]  // still fading out
    [InlineData(true, false, 1f, false)]   // the bare adult
    [InlineData(false, true, 0f, false)]   // a bare hatchling of a furry adult
    [InlineData(false, true, 0.01f, true)]
    [InlineData(false, true, 1f, true)]
    [InlineData(true, true, 0f, true)]
    [InlineData(true, true, 1f, true)]
    [InlineData(false, false, 0.5f, false)]
    public void Fur_shows_at_the_ages_that_have_it(bool baby, bool adult, float integument, bool expected) =>
        Assert.Equal(expected, AgeLooks.ShowsFur((baby, adult), integument));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void An_unknown_age_counts_as_every_age(bool baby, bool adult) =>
        Assert.Equal(baby || adult, AgeLooks.ShowsFur((baby, adult), null));

    [Fact]
    public void A_skins_masks_and_grow_fur_add_up()
    {
        Assert.Equal((true, false), AgeLooks.FurAges(null, (true, false)));
        Assert.Equal((true, false), AgeLooks.FurAges(new FurMasks(), (true, false)));
        Assert.Equal((true, true), AgeLooks.FurAges(new FurMasks { Grow = true }, (true, false)));
    }

    [Fact]
    public void A_looks_own_mask_brings_fur_to_its_ages_on_a_furry_skin()
    {
        var both = new FurMasks { Mask = new MaskSource { File = "m.png" } };
        Assert.Equal((true, true), AgeLooks.FurAges(both, (true, false)));
        Assert.Equal((false, false), AgeLooks.FurAges(both, (false, false))); // a mask alone never switches fur on
        Assert.Equal((true, false), AgeLooks.FurAges(new FurMasks { Mask = new MaskSource { Game = true } }, (true, false)));
    }

    [Fact]
    public void A_fur_age_leaves_the_other_age_bare_over_the_skins_mask()
    {
        Assert.Equal((true, false), AgeLooks.FurAges(new FurMasks { Age = FurAge.Babies, Grow = true }, (true, true)));
        Assert.Equal((false, true), AgeLooks.FurAges(new FurMasks { Age = FurAge.Adults }, (true, false)));
    }
}
