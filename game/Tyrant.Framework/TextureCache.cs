using System;
using System.Collections.Generic;
using System.IO;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Builds each mod texture once per image and slot kind (<see cref="TextureSharing"/>: identical files are one texture):
    /// from the mod's cooked pack when it can, else from the PNG. A texture no animal has worn for <see cref="Grace"/> seconds is destroyed (<see cref="TextureLeases"/>) and built again
    /// when it is next needed; before, every skin ever shown stayed in memory until the game closed.
    /// </summary>
    /// <summary>A texture's own buffer, read in place.</summary>
    internal readonly struct NativeBytes : IByteSource
    {
        private readonly Unity.Collections.NativeArray<byte> _data;

        public NativeBytes(Unity.Collections.NativeArray<byte> data) => _data = data;

        public byte At(int index) => _data[index];
    }

    internal static class TextureCache
    {
        /// <summary>Seconds a texture nobody wears is kept (clicking through skins in the Nursery does not reload them).</summary>
        private const double Grace = 60;
        private const float SweepEvery = 5f;

        private static readonly Dictionary<string, Texture2D?> Cache = new Dictionary<string, Texture2D?>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<Texture> NoFur = new HashSet<Texture>();
        private static readonly TextureLeases Leases = new TextureLeases();
        private static readonly TextureSharing Sharing = new TextureSharing();
        private static readonly Func<Replacement, SlotKind, string?> ContentOf = TexturePacks.ContentOf; // one delegate, not one per call
        private static readonly Dictionary<int, Component> Users = new Dictionary<int, Component>();
        private static readonly List<int> Gone = new List<int>();
        private static float _nextSweep;
        private static int _notedLimit;

        /// <summary>How a replacement of <paramref name="current"/> is read: as the game's own texture is (a few of its masks are stored as colours).</summary>
        public static bool IsSrgb(Texture current, SlotKind kind) => kind != SlotKind.Normal && current.isDataSRGB;

        /// <summary>
        /// How many of a mod texture's largest levels the game's texture quality leaves out (<see cref="TextureLimit"/>): Unity
        /// applies that setting to the game's own textures but not to one made by a script. Read at each load, so a texture
        /// loaded before the player changed the setting keeps its size until it is loaded again.
        /// </summary>
        public static int LevelsToSkip(int width, int height, int mipCount, bool blocks)
        {
            var limit = QualitySettings.globalTextureMipmapLimit;
            if (limit != _notedLimit)
            {
                _notedLimit = limit;
                FrameworkMod.Log.Msg(limit > 0
                    ? $"Mod textures now load at 1/{1 << limit} size, like the game's own (its texture quality setting)."
                    : "Mod textures now load at full size (the game's texture quality setting).");
            }
            return TextureLimit.Skip(width, height, mipCount, limit, blocks);
        }

        /// <summary>A skin fur mask Tyrant built that has no red anywhere: no fur, like the game's FurMaskEmpty (FurMaskContent).</summary>
        public static bool HasNoFur(Texture texture) => NoFur.Contains(texture);

        /// <summary>Notes a skin fur mask's content while its pixels are still in its buffer.</summary>
        public static void NoteFur(Texture2D texture, string textureName, int format, int width, int height, Unity.Collections.NativeArray<byte> data)
        {
            if (FurMaskContent.IsSkinFurSlot(textureName) && FurMaskContent.HasNoFur(format, width, height, data.Length, new NativeBytes(data)))
                NoFur.Add(texture);
        }

        /// <summary>
        /// The texture, built on first use. <paramref name="held"/> collects its key for <see cref="Hold"/> when an animal is
        /// going to wear it; without a holder the texture is kept for the grace time only (enough to read it once, as the
        /// masks made from a skin's map do). <paramref name="pin"/> keeps it for good: for the game's own materials, whose
        /// copies cannot be followed.
        /// </summary>
        /// <param name="srgb">The game reads this slot's image as a colour (<see cref="SkinSlotNames.IsSrgb"/>).</param>
        public static Texture2D? Get(Replacement replacement, SlotKind kind, bool srgb, List<string>? held = null, bool pin = false)
        {
            var key = Sharing.KeyOf(replacement, kind, srgb, ContentOf);
            if (!Cache.TryGetValue(key, out var texture))
            {
                texture = Load(replacement, kind, srgb, looseFirst: false);
                if (texture == null) key = Sharing.Failed(key, replacement, kind, srgb);
                Cache[key] = texture; // a failure is remembered too, so it is reported once
                if (texture != null) _bytes += BytesOf(texture);
            }
            if (texture == null) return null;
            if (pin) Leases.Pin(key);
            Leases.Touch(key, Time.realtimeSinceStartup);
            held?.Add(key);
            return texture;
        }

        /// <summary>What the loaded mod textures take on the graphics card.</summary>
        private static long _bytes;

        /// <summary>For the performance report.</summary>
        public static long LoadedBytes => _bytes;

        public static int LoadedCount => Cache.Count;

        private static long _notedBytes;
        private const long NoteEvery = 256L << 20;

        private static long BytesOf(Texture2D texture) =>
            UnityTextureFormats.IsKnown((int)texture.format)
                ? UnityTextureFormats.DataLength((int)texture.format, texture.width, texture.height, texture.mipmapCount)
                : TextureLimit.PixelsBefore(texture.width, texture.height, texture.mipmapCount) * 4;

        /// <summary>A log line each time the mod textures reach another 256 MB, so a report of a slow game shows whether they are the reason.</summary>
        private static void NoteSize()
        {
            if (_bytes < _notedBytes + NoteEvery) return;
            _notedBytes = _bytes / NoteEvery * NoteEvery;
            FrameworkMod.Log.Msg($"Mod textures in use: {Cache.Count}, {_bytes >> 20} MB of graphics memory (this computer has {SystemInfo.graphicsMemorySize} MB).");
        }

        /// <summary>The mod textures this animal wears now (the keys <see cref="Get"/> collected); what it wore before is let go.</summary>
        public static void Hold(Component animal, List<string> keys)
        {
            var id = animal.GetInstanceID();
            if (keys.Count == 0 && !Users.ContainsKey(id)) return;
            Leases.Hold(id, keys, Time.realtimeSinceStartup);
            if (keys.Count == 0) Users.Remove(id);
            else Users[id] = animal;
        }

        public static void Release(Component animal)
        {
            var id = animal.GetInstanceID();
            if (Users.Remove(id)) Leases.Release(id, Time.realtimeSinceStartup);
        }

        /// <summary>Every frame (FrameworkMod.OnUpdate); every few seconds it lets go of animals that are gone and destroys unworn textures.</summary>
        public static void Tick()
        {
            if (Cache.Count == 0 || Time.realtimeSinceStartup < _nextSweep) return;
            var now = Time.realtimeSinceStartup;
            _nextSweep = now + SweepEvery;
            try
            {
                Gone.Clear();
                foreach (var pair in Users)
                    if (pair.Value == null) Gone.Add(pair.Key); // destroyed (Unity's own null)
                foreach (var id in Gone)
                {
                    Users.Remove(id);
                    Leases.Release(id, now);
                }
                TemplateTextures.KeepPending(Leases, now);
                foreach (var key in Leases.Collect(now, Grace))
                {
                    if (!Cache.TryGetValue(key, out var texture)) continue;
                    Cache.Remove(key);
                    Sharing.Forget(key);
                    if (texture == null) continue;
                    _bytes -= BytesOf(texture);
                    NoFur.Remove(texture);
                    UnityEngine.Object.Destroy(texture);
                }
                NoteSize();
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning("Unused mod textures could not be freed this time: " + ex.Message);
            }
        }

        /// <summary>
        /// Builds the texture without caching it: the caller owns (and destroys) it. With <paramref name="looseFirst"/> a PNG on
        /// disk wins over the cooked pack entry: an image saved in game is newer than the mod's cooked copy.
        /// </summary>
        public static Texture2D? Load(Replacement replacement, SlotKind kind, bool srgb, bool looseFirst)
        {
            try
            {
                return Build(replacement, kind, srgb, looseFirst);
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error($"{replacement.ModId}: {Path.GetFileName(replacement.FilePath)} could not be loaded ({ex.Message}); {replacement.Texture} stays vanilla.");
                return null;
            }
        }

        private static Texture2D? Build(Replacement replacement, SlotKind kind, bool srgb, bool looseFirst)
        {
            var file = Path.GetFileName(replacement.FilePath);
            if (!File.Exists(replacement.FilePath))
            {
                // A slim install: Tyrant left the PNG out because the pack holds it.
                var packed = TexturePacks.LoadWithoutSource(replacement, kind, srgb, out var reason);
                if (packed != null) return packed;
                FrameworkMod.Log.Error($"{replacement.ModId}: file {file} is missing{reason} — reinstall the mod from Tyrant; {replacement.Texture} stays vanilla.");
                return null;
            }

            var cooked = looseFirst ? null : TexturePacks.Load(replacement, kind, srgb);
            if (cooked != null) return cooked;

            // Not cooked: decode the PNG straight into a texture and work on Unity's own buffer (no managed pixel copies).
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, !srgb) { name = replacement.Texture };
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(replacement.FilePath), false))
                {
                    UnityEngine.Object.Destroy(texture);
                    FrameworkMod.Log.Error($"{replacement.ModId}: {file} is not a readable PNG; {replacement.Texture} stays vanilla.");
                    return null;
                }
                if (kind == SlotKind.Normal) PackNormals(texture, replacement, file);
                texture = Reduced(texture, linear: !srgb);
                NoteFur(texture, replacement.Texture, (int)texture.format, texture.width, texture.height, texture.GetRawTextureData<byte>());
                if (texture.width % 4 == 0 && texture.height % 4 == 0) texture.Compress(true); // DXT5 (RGBA source)
                else FrameworkMod.Log.Warning($"{replacement.ModId}: {file} is {texture.width}x{texture.height}; sizes divisible by 4 use less memory.");
                texture.Apply(false, true); // no longer readable: frees the CPU copy
                return texture;
            }
            catch
            {
                UnityEngine.Object.Destroy(texture);
                throw;
            }
        }

        /// <summary>
        /// The decoded texture without the levels the game's texture quality leaves out: a smaller copy (the given one is
        /// destroyed), or the texture itself when nothing is left out.
        /// </summary>
        private static Texture2D Reduced(Texture2D texture, bool linear)
        {
            int width = texture.width, height = texture.height, mips = texture.mipmapCount;
            var skip = LevelsToSkip(width, height, mips, blocks: width % 4 == 0 && height % 4 == 0); // else it cannot be compressed anyway
            if (skip == 0) return texture;
            var data = texture.GetRawTextureData<byte>();
            var pixelBytes = data.Length / TextureLimit.PixelsBefore(width, height, mips);
            var before = (int)(TextureLimit.PixelsBefore(width, height, skip) * pixelBytes);
            var small = new Texture2D(TextureLimit.Side(width, skip), TextureLimit.Side(height, skip), texture.format, mips - skip, linear) { name = texture.name };
            try
            {
                var target = small.GetRawTextureData<byte>();
                Unity.Collections.NativeArray<byte>.Copy(data, before, target, 0, target.Length);
            }
            catch
            {
                UnityEngine.Object.Destroy(small);
                throw;
            }
            UnityEngine.Object.Destroy(texture);
            return small;
        }

        /// <summary>A standard normal map -> Unity's packed form, in the texture's own buffer (level 0), then mips rebuilt.</summary>
        private static void PackNormals(Texture2D texture, Replacement replacement, string file)
        {
            int r, g, b, a;
            if (texture.format == TextureFormat.RGBA32) (r, g, b, a) = (0, 1, 2, 3);
            else if (texture.format == TextureFormat.ARGB32) (a, r, g, b) = (0, 1, 2, 3);
            else
            {
                FrameworkMod.Log.Warning($"{replacement.ModId}: {file} loaded as {texture.format}; it is used as-is.");
                return;
            }
            var data = texture.GetRawTextureData<byte>();
            var pixels = texture.width * texture.height;
            var step = NormalMaps.SampleStep(pixels);
            var sample = new byte[(pixels + step - 1) / step * 4];
            for (int p = 0, s = 0; p < pixels && s < sample.Length; p += step, s += 4)
            {
                var i = p * 4;
                (sample[s], sample[s + 1], sample[s + 2], sample[s + 3]) = (data[i + r], data[i + g], data[i + b], data[i + a]);
            }
            var shape = NormalMaps.Classify(sample);
            if (shape == NormalMapKind.Unknown)
            {
                FrameworkMod.Log.Warning($"{replacement.ModId}: {file} does not look like a normal map; it is used as-is.");
                return;
            }
            if (shape != NormalMapKind.Standard) return;
            for (var p = 0; p < pixels; p++)
            {
                var i = p * 4;
                var x = data[i + r];
                var y = data[i + g];
                data[i + r] = 255;
                data[i + b] = y;
                data[i + a] = x;
            }
            texture.Apply(true, false); // rebuild the mips from the packed level 0
        }
    }
}
