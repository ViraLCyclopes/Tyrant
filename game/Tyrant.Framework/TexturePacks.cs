using System;
using System.Collections.Generic;
using System.IO;
using Tyrant.Framework.Core;
using Unity.Collections;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Each mod's textures.tpack (written by Tyrant at install and export): the table is read once at start; a texture is
    /// streamed from the pack straight into Unity's buffer through one reused 1 MB buffer, never as a whole managed array.
    /// </summary>
    internal static class TexturePacks
    {
        private sealed class Pack
        {
            public Pack(string modId, string path, Dictionary<string, TexturePackEntry>? byKey)
            {
                ModId = modId;
                Path = path;
                ByKey = byKey;
            }

            public string ModId { get; }
            public string Path { get; }
            public Dictionary<string, TexturePackEntry>? ByKey { get; }
            public bool Noted { get; set; }
        }

        private static readonly Dictionary<string, Pack> ByMod = new Dictionary<string, Pack>(StringComparer.Ordinal);
        private static byte[]? _buffer;

        private static string Key(string fullPath, SlotKind kind) => fullPath + "|" + (int)kind;

        public static void Start(IEnumerable<LoadedMod> mods)
        {
            foreach (var mod in mods)
            {
                var path = System.IO.Path.Combine(mod.Directory, TexturePack.FileName);
                Dictionary<string, TexturePackEntry>? byKey = null;
                if (File.Exists(path))
                {
                    try
                    {
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
                        var pack = TexturePack.Read(stream);
                        byKey = new Dictionary<string, TexturePackEntry>(StringComparer.OrdinalIgnoreCase);
                        foreach (var entry in pack.Entries)
                        {
                            string full;
                            try { full = System.IO.Path.GetFullPath(System.IO.Path.Combine(mod.Directory, entry.Source)); }
                            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException) { continue; }
                            if (ModPaths.IsInside(full, mod.Directory)) byKey[Key(full, entry.Kind)] = entry;
                        }
                    }
                    catch (Exception ex) when (ex is TexturePackException || ex is IOException || ex is UnauthorizedAccessException)
                    {
                        FrameworkMod.Log.Warning($"{mod.Manifest.Id}: its cooked textures (textures.tpack) cannot be used ({ex.Message}); its PNGs are used instead. Reinstall it from Tyrant.");
                        byKey = null;
                    }
                }
                ByMod[mod.Manifest.Id] = new Pack(mod.Manifest.Id, path, byKey) { Noted = byKey == null && File.Exists(path) };
            }
        }

        /// <summary>
        /// What the image a replacement loads is (<see cref="TextureSharing.Content"/>), decided as <see cref="TextureCache"/>
        /// loads it: the cooked copy when it is usable, else the PNG; null when there is neither.
        /// </summary>
        public static string? ContentOf(Replacement replacement, SlotKind kind)
        {
            bool Supported(int format) => SystemInfo.SupportsTextureFormat((TextureFormat)format);
            TexturePackEntry? entry = null;
            if (ByMod.TryGetValue(replacement.ModId, out var pack)) pack.ByKey?.TryGetValue(Key(replacement.FilePath, kind), out entry);
            if (!File.Exists(replacement.FilePath))
                return TexturePack.UsableWithoutSource(entry, Supported) ? TextureSharing.Content(entry!.Fingerprint, entry) : null;
            TextureFingerprint png;
            try { png = TextureFingerprint.Of(replacement.FilePath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; } // the load reports it
            return TextureSharing.Content(png, TexturePack.Usable(entry, png, Supported) ? entry : null);
        }

        /// <summary>The cooked texture, or null when the PNG must be used (not cooked, edited since, unsupported, unreadable).</summary>
        /// <param name="srgb">How the slot reads it; the pack's own flag is not used: before 0.2.5 a pattern map was cooked as linear.</param>
        public static Texture2D? Load(Replacement replacement, SlotKind kind, bool srgb)
        {
            if (!ByMod.TryGetValue(replacement.ModId, out var pack)) return null;
            if (pack.ByKey == null || !pack.ByKey.TryGetValue(Key(replacement.FilePath, kind), out var entry))
            {
                NoteUncooked(pack);
                return null;
            }
            TextureFingerprint source;
            try { source = TextureFingerprint.Of(replacement.FilePath); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; } // TextureCache reports the PNG
            if (!TexturePack.Usable(entry, source, format => SystemInfo.SupportsTextureFormat((TextureFormat)format)))
            {
                NoteUncooked(pack);
                return null;
            }
            return Upload(pack, entry, replacement, srgb, "its PNG is used");
        }

        /// <summary>
        /// A slim install (Tyrant left the PNG out): the cooked texture without a fingerprint check; null, with the reason
        /// for the log when there is one, when the pack has no usable entry.
        /// </summary>
        public static Texture2D? LoadWithoutSource(Replacement replacement, SlotKind kind, bool srgb, out string? reason)
        {
            reason = null;
            if (!ByMod.TryGetValue(replacement.ModId, out var pack) || pack.ByKey == null || !pack.ByKey.TryGetValue(Key(replacement.FilePath, kind), out var entry))
                return null;
            if (!TexturePack.UsableWithoutSource(entry, format => SystemInfo.SupportsTextureFormat((TextureFormat)format)))
            {
                reason = $"; its cooked copy is {UnityTextureFormats.Name(entry.Format)}, which this graphics card cannot show (set it to DXT in Tyrant and reinstall)";
                return null;
            }
            return Upload(pack, entry, replacement, srgb, "it stays vanilla");
        }

        private static Texture2D? Upload(Pack pack, TexturePackEntry entry, Replacement replacement, bool srgb, string otherwise)
        {
            // The game's texture quality: the largest levels it leaves out are never read from the pack.
            var skip = TextureCache.LevelsToSkip(entry.Width, entry.Height, entry.MipCount, blocks: true);
            int width = TextureLimit.Side(entry.Width, skip), height = TextureLimit.Side(entry.Height, skip);
            var before = UnityTextureFormats.DataLength(entry.Format, entry.Width, entry.Height, skip);
            var length = entry.Length - before;
            var texture = new Texture2D(width, height, (TextureFormat)entry.Format, entry.MipCount - skip, !srgb) { name = replacement.Texture };
            try
            {
                var data = texture.GetRawTextureData<byte>();
                if (data.Length != length) throw new InvalidDataException($"Unity expects {data.Length} bytes, the pack has {length}");
                var buffer = _buffer ??= new byte[1 << 20];
                using (var stream = new FileStream(pack.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096))
                {
                    stream.Position = entry.Offset + before;
                    long done = 0;
                    while (done < length)
                    {
                        var n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, length - done));
                        if (n <= 0) throw new EndOfStreamException("textures.tpack is cut short");
                        NativeArray<byte>.Copy(buffer, 0, data, (int)done, n);
                        done += n;
                    }
                }
                TextureCache.NoteFur(texture, replacement.Texture, entry.Format, width, height, data);
                texture.Apply(false, true); // upload; no CPU copy kept
                return texture;
            }
            catch (Exception ex)
            {
                UnityEngine.Object.Destroy(texture);
                FrameworkMod.Log.Warning($"{replacement.ModId}: cooked {entry.Source} could not be loaded ({ex.Message}); {otherwise}.");
                return null;
            }
        }

        private static void NoteUncooked(Pack pack)
        {
            if (pack.Noted) return;
            pack.Noted = true;
            FrameworkMod.Log.Msg($"{pack.ModId}: textures are not cooked (install it from Tyrant for faster, lighter loading).");
        }
    }
}
