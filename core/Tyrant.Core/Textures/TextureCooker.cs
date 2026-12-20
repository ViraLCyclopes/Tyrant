using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using StbImageSharp;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Textures;

/// <summary>One texture ready for Unity: compressed mips, largest first, bottom row first (LoadRawTextureData's layout).</summary>
public sealed record CookedTexture(int Format, bool Linear, int Width, int Height, int MipCount, byte[] Data);

/// <summary>Compresses a mod's PNG the way the game's own textures are (spec: docs/superpowers/specs/2026-10-10-tyrant-texture-cooking-design.md).</summary>
public static class TextureCooker
{
    /// <summary>Raise when the output for the same PNG changes, so cached textures are cooked again.</summary>
    public const int Version = 2;

    public static int FormatFor(SlotKind kind, TextureCompression mode, bool opaque) =>
        mode == TextureCompression.Bc7 ? UnityTextureFormats.Bc7
        : kind != SlotKind.Normal && opaque ? UnityTextureFormats.Dxt1
        : UnityTextureFormats.Dxt5;

    /// <summary>The size a texture is cooked at: each side up to a multiple of 4.</summary>
    public static (int Width, int Height) CookedSize(int width, int height) => ((width + 3) / 4 * 4, (height + 3) / 4 * 4);

    public static CookedTexture CookPng(string path, SlotKind kind, TextureCompression mode)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        return Cook(image.Data, image.Width, image.Height, kind, mode);
    }

    /// <param name="rgba">Top row first, 4 bytes per pixel; not changed.</param>
    /// <param name="texconv">Runs BC7 on the graphics card; null for the copy shipped with Tyrant.</param>
    /// <param name="srgbMask">A mask the game stores as a colour image (a pattern map): its mips average in linear light, and it is not linear.</param>
    /// <param name="slower">Called when BC7 cannot use texconv and falls back to BCnEncoder (much slower).</param>
    public static CookedTexture Cook(byte[] rgba, int width, int height, SlotKind kind, TextureCompression mode,
        Texconv? texconv = null, Action? slower = null, CancellationToken ct = default, bool srgbMask = false)
    {
        ct.ThrowIfCancellationRequested();
        var srgb = kind == SlotKind.Color || srgbMask;
        var pixels = (byte[])rgba.Clone();
        var filter = srgb ? MipFilter.Srgb : MipFilter.Plain;
        if (kind == SlotKind.Normal)
        {
            var shape = NormalMaps.Classify(pixels);
            if (shape == NormalMapKind.Standard) NormalMaps.PackForUnity(pixels);
            if (shape != NormalMapKind.Unknown) filter = MipFilter.PackedNormal; // an unknown map is used as-is (Check warns)
        }
        var format = FormatFor(kind, mode, Pixels.IsOpaque(pixels));
        (pixels, width, height) = MipChain.ScaleToMultipleOf4(pixels, width, height);
        MipChain.FlipRows(pixels, width, height);
        var levels = MipChain.Build(pixels, width, height, filter);
        var data = format == UnityTextureFormats.Bc7
            ? Bc7(levels, texconv ?? Texconv.Default, slower, ct)
            : Encode(levels, format, CompressionQuality.Balanced, ct);
        return new CookedTexture(format, !srgb, width, height, levels.Count, data);
    }

    /// <summary>BC7 through texconv; without it, BCnEncoder's fast BC7 (its balanced one takes minutes per 4K texture).</summary>
    private static byte[] Bc7(List<MipLevel> levels, Texconv texconv, Action? slower, CancellationToken ct)
    {
        try
        {
            return texconv.CompressBc7(levels, ct);
        }
        catch (TexconvException)
        {
            slower?.Invoke();
            return Encode(levels, UnityTextureFormats.Bc7, CompressionQuality.Fast, ct);
        }
    }

    private static byte[] Encode(List<MipLevel> levels, int format, CompressionQuality quality, CancellationToken ct)
    {
        var encoder = new BcEncoder();
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.Quality = quality;
        encoder.OutputOptions.Format = format == UnityTextureFormats.Dxt1 ? CompressionFormat.Bc1
            : format == UnityTextureFormats.Dxt5 ? CompressionFormat.Bc3 : CompressionFormat.Bc7;
        encoder.Options.IsParallel = true;
        var data = new byte[UnityTextureFormats.DataLength(format, levels[0].Width, levels[0].Height, levels.Count)];
        var at = 0;
        foreach (var level in levels)
        {
            ct.ThrowIfCancellationRequested();
            // The async form is the one that takes a cancellation token; it is waited on here (cooking runs in a job or the CLI).
            var block = encoder.EncodeToRawBytesAsync(level.Rgba.AsMemory(), level.Width, level.Height, PixelFormat.Rgba32, ct).GetAwaiter().GetResult()[0];
            block.CopyTo(data, at);
            at += block.Length;
        }
        if (at != data.Length) throw new InvalidOperationException($"Cooked {at} bytes, expected {data.Length}.");
        return data;
    }
}
