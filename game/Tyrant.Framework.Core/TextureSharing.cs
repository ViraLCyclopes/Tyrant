using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// Under which key a mod texture is kept: by what the image is, not by its file. Mods repeat images a lot (a baby's and a
    /// female's copies of the male's, the same map in several skins), and each copy used to take its own memory on the graphics
    /// card. Images that are the same and read the same way are now one texture, across slots, skins and mods.
    /// </summary>
    public sealed class TextureSharing
    {
        // A hit needs only the existing path and a value tuple, without formatting a key for every animal.
        private readonly Dictionary<(SlotKind, bool), Dictionary<string, string>> _keys = new();
        private readonly Dictionary<string, List<(Dictionary<string, string> Keys, string Path)>> _usesOf = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The pack's sampled PNG fingerprint and the upload format. A fingerprint is not a full file comparison.</summary>
        /// <param name="cooked">The pack's copy that will be loaded; null when the PNG itself is.</param>
        public static string Content(TextureFingerprint png, TexturePackEntry? cooked) =>
            cooked == null ? png + "|png" : $"{png}|{cooked.Format}|{cooked.Width}x{cooked.Height}|{cooked.MipCount}";

        /// <summary>
        /// The texture's key. A fur mask is only shared within its skin: whose fur it is, is told by the texture's name
        /// (<see cref="FurMaskContent.IsFurOf"/>).
        /// </summary>
        /// <param name="content">What the image is (<see cref="Content"/>), asked once per file until <see cref="Forget"/>; null when it cannot be read: the file then keeps a key of its own.</param>
        public string KeyOf(Replacement replacement, SlotKind kind, bool srgb, Func<Replacement, SlotKind, string?> content)
        {
            var path = replacement.FilePath;
            if (FurMaskContent.IsSkinFurSlot(replacement.Texture))
                return path + Suffix(kind, srgb) + "|" + replacement.Texture.Substring(0, replacement.Texture.LastIndexOf(':'));
            if (!_keys.TryGetValue((kind, srgb), out var keys))
                _keys[(kind, srgb)] = keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (keys.TryGetValue(path, out var key)) return key;
            key = (content(replacement, kind) ?? path) + Suffix(kind, srgb);
            keys[path] = key;
            if (!_usesOf.TryGetValue(key, out var uses)) _usesOf[key] = uses = new();
            uses.Add((keys, path));
            return key;
        }

        private static string Suffix(SlotKind kind, bool srgb) => "|" + kind + (srgb ? "|srgb" : "");

        /// <summary>Remember a failed upload only for this file. A duplicate in another mod may still load.</summary>
        public string Failed(string key, Replacement replacement, SlotKind kind, bool srgb)
        {
            if (FurMaskContent.IsSkinFurSlot(replacement.Texture)) return key;
            Forget(key);
            return _keys[(kind, srgb)][replacement.FilePath] = replacement.FilePath + Suffix(kind, srgb);
        }

        /// <summary>The texture was freed: its files are looked at again before the next load (they may have changed on disk).</summary>
        public void Forget(string key)
        {
            if (!_usesOf.TryGetValue(key, out var uses)) return;
            _usesOf.Remove(key);
            foreach (var use in uses) use.Keys.Remove(use.Path);
        }
    }
}
