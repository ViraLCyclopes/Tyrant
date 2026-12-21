using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

/// <summary>Identical images load once, whatever files, slots, skins or mods they come from.</summary>
public class TextureSharingTests
{
    private readonly TextureSharing _sharing = new();
    private int _reads;

    private string Key(string mod, string name, string file, string? content, SlotKind kind = SlotKind.Color, bool srgb = true) =>
        _sharing.KeyOf(new Replacement(mod, name, file), kind, srgb, (_, _) => { _reads++; return content; });

    [Fact]
    public void The_same_image_under_other_names_is_one_texture()
    {
        var male = Key("a", "a/red:diffuse", @"C:\mods\a\male.png", "10:aa");

        Assert.Equal(male, Key("a", "a/red:infantDiffuse", @"C:\mods\a\baby.png", "10:aa"));
        Assert.Equal(male, Key("b", "b/blue:diffuse", @"C:\mods\b\male.png", "10:aa")); // another mod
        Assert.NotEqual(male, Key("a", "a/red:diffuse", @"C:\mods\a\other.png", "10:bb"));
    }

    [Fact]
    public void An_image_read_another_way_is_another_texture()
    {
        var colour = Key("a", "a/red:pattern", @"C:\m\x.png", "10:aa", SlotKind.Data, srgb: true);

        Assert.NotEqual(colour, Key("a", "a/red:extra", @"C:\m\y.png", "10:aa", SlotKind.Data, srgb: false));
        Assert.NotEqual(colour, Key("a", "a/red:normal", @"C:\m\z.png", "10:aa", SlotKind.Normal, srgb: false));
    }

    [Fact]
    public void Fur_masks_stay_with_their_skin()
    {
        // MaterialsModule tells whose fur a mask is by the texture's name (FurMaskContent.IsFurOf).
        var red = Key("a", "a/red:fur", @"C:\m\fur.png", "10:aa", SlotKind.Data, srgb: false);

        Assert.Equal(red, Key("a", "a/red:infantFur", @"C:\m\fur.png", "10:aa", SlotKind.Data, srgb: false)); // one file, one skin
        Assert.NotEqual(red, Key("a", "a/blue:fur", @"C:\m\fur.png", "10:aa", SlotKind.Data, srgb: false));
        Assert.NotEqual(red, Key("b", "b/red:fur", @"C:\n\fur.png", "10:aa", SlotKind.Data, srgb: false));
    }

    [Fact]
    public void A_file_is_read_once_until_its_texture_is_freed()
    {
        var key = Key("a", "a/red:diffuse", @"C:\m\x.png", "10:aa");
        Key("a", "a/red:diffuse", @"c:\M\X.png", "10:aa");
        Assert.Equal(1, _reads);

        _sharing.Forget(key); // the PNG may be another image by the time it is loaded again

        Assert.NotEqual(key, Key("a", "a/red:diffuse", @"C:\m\x.png", "10:bb"));
        Assert.Equal(2, _reads);
    }

    [Fact]
    public void A_file_that_cannot_be_read_keeps_its_own_key()
    {
        var missing = Key("a", "a/red:diffuse", @"C:\m\x.png", null);

        Assert.NotEqual(missing, Key("a", "a/red:diffuse", @"C:\m\y.png", null));
        Assert.Equal(missing, Key("a", "a/red:diffuse", @"C:\m\x.png", null));
        Assert.Equal(2, _reads);
    }

    [Fact]
    public void A_broken_pack_cannot_poison_a_duplicate_in_another_mod()
    {
        var file = new Replacement("a", "a/red:diffuse", @"C:\modsad.png");
        var shared = Key("a", file.Texture, file.FilePath, "10:aa");
        var failed = _sharing.Failed(shared, file, SlotKind.Color, true);

        Assert.NotEqual(shared, failed);
        Assert.Equal(shared, Key("b", "b/blue:diffuse", @"C:\mods\good.png", "10:aa"));
        _sharing.Forget(shared);
        Assert.Equal(failed, Key("a", file.Texture, file.FilePath, "10:aa"));
        Assert.Equal(2, _reads);
    }

    [Fact]
    public void Cooked_copies_are_the_same_only_when_cooked_the_same_way()
    {
        var png = new TextureFingerprint(10, 0xAA);
        TexturePackEntry Entry(int format, int side = 1024) => new() { Fingerprint = png, Format = format, Width = side, Height = side, MipCount = 11 };

        Assert.Equal(TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1)), TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1)));
        Assert.NotEqual(TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1)), TextureSharing.Content(png, Entry(UnityTextureFormats.Bc7)));
        Assert.NotEqual(TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1)), TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1, 512)));
        Assert.NotEqual(TextureSharing.Content(png, Entry(UnityTextureFormats.Dxt1)), TextureSharing.Content(png, null));
    }
}
