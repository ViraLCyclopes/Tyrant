using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

/// <summary>Mod textures at the game's texture quality: how many of the largest mips are left out, and where the rest starts.</summary>
public class TextureLimitTests
{
    [Theory]
    [InlineData(4096, 4096, 13, 0, 0)] // Full
    [InlineData(4096, 4096, 13, 1, 1)] // Half
    [InlineData(4096, 4096, 13, 2, 2)] // Quarter
    [InlineData(4096, 2048, 13, 2, 2)]
    [InlineData(4096, 4096, 13, -1, 0)]
    [InlineData(4096, 4096, 1, 2, 0)] // no smaller level to use
    [InlineData(4096, 4096, 2, 2, 1)]
    public void Leaves_out_the_levels_the_setting_asks_for(int width, int height, int mips, int limit, int expected) =>
        Assert.Equal(expected, TextureLimit.Skip(width, height, mips, limit, blocks: true));

    [Theory]
    [InlineData(1020, 1020, 10, 2, 0)] // 510 is not whole 4×4 blocks: the graphics card refuses it as a largest level
    [InlineData(1000, 2000, 11, 2, 1)] // 500×1000, then 250
    [InlineData(8, 8, 4, 2, 1)]
    [InlineData(4, 4, 3, 2, 0)]
    public void A_compressed_texture_keeps_whole_blocks(int width, int height, int mips, int limit, int expected) =>
        Assert.Equal(expected, TextureLimit.Skip(width, height, mips, limit, blocks: true));

    [Fact]
    public void An_uncompressed_texture_takes_any_size()
    {
        Assert.Equal(2, TextureLimit.Skip(1001, 1001, 10, 2, blocks: false));
        Assert.Equal((250, 250), (TextureLimit.Side(1001, 2), TextureLimit.Side(1001, 2)));
        Assert.Equal(1, TextureLimit.Side(3, 2));
    }

    [Theory]
    [InlineData(UnityTextureFormats.Dxt1)]
    [InlineData(UnityTextureFormats.Dxt5)]
    [InlineData(UnityTextureFormats.Bc7)]
    public void What_is_left_is_exactly_the_smaller_textures_data(int format)
    {
        var skip = TextureLimit.Skip(4096, 2048, 13, 2, blocks: true);

        var offset = UnityTextureFormats.DataLength(format, 4096, 2048, skip);

        Assert.Equal(UnityTextureFormats.DataLength(format, 4096, 2048, 13) - offset,
            UnityTextureFormats.DataLength(format, TextureLimit.Side(4096, skip), TextureLimit.Side(2048, skip), 13 - skip));
    }

    [Fact]
    public void Uncompressed_levels_are_counted_by_the_pixel()
    {
        Assert.Equal(0, TextureLimit.PixelsBefore(1001, 600, 0));
        Assert.Equal(1001 * 600 + 500 * 300, TextureLimit.PixelsBefore(1001, 600, 2));
    }
}
