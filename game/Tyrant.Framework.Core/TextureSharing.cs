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
        private readonly Dictionary<string, string> _keyOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _usesOf = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// What an image is: its PNG's fingerprint and, for a cooked copy, how it was cooked. The fingerprint covers the first and
        /// last 64 KB only, but a PNG's data ends with a checksum of all its pixels, so another image has another fingerprint.
        /// </summary>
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
            var read = "|" + kind + (srgb ? "|srgb" : "");
            var use = replacement.FilePath + read;
            if (FurMaskContent.IsSkinFurSlot(replacement.Texture)) return use + "|" + replacement.Texture.Substring(0, replacement.Texture.LastIndexOf(':'));
            if (_keyOf.TryGetValue(use, out var key)) return key;
            var image = content(replacement, kind);
            key = image == null ? use : image + read;
            _keyOf[use] = key;
            if (!_usesOf.TryGetValue(key, out var uses)) _usesOf[key] = uses = new List<string>();
            uses.Add(use);
            return key;
        }

        /// <summary>The texture was freed: its files are looked at again before the next load (they may have changed on disk).</summary>
        public void Forget(string key)
        {
            if (!_usesOf.TryGetValue(key, out var uses)) return;
            _usesOf.Remove(key);
            foreach (var use in uses) _keyOf.Remove(use);
        }
    }
}
