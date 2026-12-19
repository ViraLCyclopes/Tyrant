using System;
using System.Collections.Generic;
using System.Linq;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// The lighting blocks of every enabled mod: per species, mod skin and vanilla skin, the later mod in the load order wins the
    /// whole block (an override is a message), as material blocks do.
    /// </summary>
    public sealed class LightingTable
    {
        private readonly Dictionary<string, (LightingSettings Settings, string ModId)> _species =
            new Dictionary<string, (LightingSettings, string)>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (LightingSettings Settings, string ModId)> _skins =
            new Dictionary<string, (LightingSettings, string)>(StringComparer.Ordinal);
        private readonly Dictionary<string, (LightingSettings Settings, string ModId)> _vanilla =
            new Dictionary<string, (LightingSettings, string)>(StringComparer.OrdinalIgnoreCase);

        public bool HasAny => _species.Count > 0 || _skins.Count > 0 || _vanilla.Count > 0;

        public LightingSettings? Species(string speciesId) => _species.TryGetValue(speciesId, out var found) ? found.Settings : null;

        /// <summary>A mod skin's block by its key (<see cref="SkinEntry.Key"/>).</summary>
        public LightingSettings? Skin(string skinKey) => _skins.TryGetValue(skinKey, out var found) ? found.Settings : null;

        public LightingSettings? VanillaSkin(string species, string skinName) =>
            _vanilla.TryGetValue(species + "/" + skinName, out var found) ? found.Settings : null;

        public IEnumerable<(MaterialOwnerKind Kind, string Key, LightingSettings Settings)> All =>
            _species.Select(p => (MaterialOwnerKind.Species, p.Key, p.Value.Settings))
                .Concat(_skins.Select(p => (MaterialOwnerKind.Skin, p.Key, p.Value.Settings)))
                .Concat(_vanilla.Select(p => (MaterialOwnerKind.VanillaSkin, p.Key, p.Value.Settings)));

        public static LightingTable Build(IReadOnlyList<LoadedMod> mods, out List<string> messages)
        {
            var table = new LightingTable();
            messages = new List<string>();
            foreach (var mod in mods)
            {
                var id = mod.Manifest.Id;
                Add(table._species, mod.Manifest.SpeciesLighting, id, messages);
                Add(table._vanilla, mod.Manifest.VanillaSkinLighting, id, messages);
                foreach (var skin in mod.Manifest.Skins)
                    if (skin.Lighting is { IsEmpty: false } lighting) table._skins[skin.Key(id)] = (lighting, id);
            }
            return table;
        }

        private static void Add(Dictionary<string, (LightingSettings Settings, string ModId)> into, Dictionary<string, LightingSettings> blocks,
            string id, List<string> messages)
        {
            foreach (var block in blocks)
            {
                if (block.Value.IsEmpty) continue;
                if (into.TryGetValue(block.Key, out var earlier) && earlier.ModId != id)
                    messages.Add($"{block.Key}: '{id}' sets its lighting, overriding '{earlier.ModId}' (the later mod in the load order wins).");
                into[block.Key] = (block.Value, id);
            }
        }

        /// <summary>Enabled mods (in load order) whose species or vanilla skin lighting a later one overrides, for the Mods tab.</summary>
        public static IReadOnlyList<MaterialClash> Clashes(IReadOnlyList<(string ModId, ModManifest Manifest)> enabledInLoadOrder)
        {
            var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var clashes = new List<MaterialClash>();
            foreach (var (id, manifest) in enabledInLoadOrder)
                foreach (var (prefix, blocks) in new[] { ("species:", manifest.SpeciesLighting), ("vanilla:", manifest.VanillaSkinLighting) })
                    foreach (var block in blocks.Where(b => !b.Value.IsEmpty))
                    {
                        var key = prefix + block.Key;
                        if (owner.TryGetValue(key, out var earlier) && earlier != id) clashes.Add(new MaterialClash(block.Key, "lighting", earlier, id));
                        owner[key] = id;
                    }
            return clashes;
        }
    }
}
