using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>PK requires six loaded references. Covered slots can share a provider already in use.</summary>
    public sealed class TemplateTexturePlan
    {
        // Prefer the infant extra map when every slot is covered. Leave patterns and fur to PK.
        public static readonly IReadOnlyList<string> Slots = Array.AsReadOnly(new[]
            { "infantExtra", "extra", "infantNormal", "normal", "infantDiffuse", "diffuse" });

        public int Anchor { get; }
        public int RedirectMask { get; }
        public int Before { get; }
        public int After { get; }

        private TemplateTexturePlan(int anchor, int mask, int before, int after)
            => (Anchor, RedirectMask, Before, After) = (anchor, mask, before, after);

        public bool Redirect(int index) => (RedirectMask & (1 << index)) != 0;

        /// <summary>Only successful mod uploads count. A key still used by any uncovered slot must stay loaded.</summary>
        public static TemplateTexturePlan? Create(IReadOnlyList<string> keys, Func<string, bool> loaded)
        {
            if (keys.Count != Slots.Count) return null;
            var all = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key)) return null;
                all.Add(key);
            }
            if (all.Count <= 1) return null;
            var keep = new HashSet<string>(StringComparer.Ordinal);
            var anchor = -1;
            for (int i = 0; i < Slots.Count; i++)
            {
                if (loaded(Slots[i])) continue;
                if (anchor < 0) anchor = i;
                keep.Add(keys[i]);
            }
            if (anchor < 0)
            {
                anchor = 0;
                keep.Add(keys[anchor]);
            }
            if (keep.Count == all.Count) return null;
            var mask = 0;
            for (int i = 0; i < Slots.Count; i++)
                if (!keep.Contains(keys[i])) mask |= 1 << i;
            return new TemplateTexturePlan(anchor, mask, all.Count, keep.Count);
        }
    }
}
