using System;
using System.Collections.Generic;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Texture replacements on any object (fences, buildings, scenery): points material texture properties whose texture
    /// has a replaced name at the mod's texture. Runs when a scene loads, then every two seconds or more
    /// (<see cref="MaterialSwap.WaitAfter"/>) over materials not seen before: objects arrive through Addressables and GPU instancing, so there is no single hook. Animals keep their own
    /// exact hook (AnimalTexturePatch). The game's textures are never changed, only which texture a material uses.
    /// </summary>
    internal static class MaterialTextureModule
    {
        private static MaterialSwap? _swap;
        private static float _next;
        private static readonly HashSet<string> Announced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Start()
        {
            var table = FrameworkMod.Replacements;
            _swap = new MaterialSwap(name => table.TryGet(name, out _), table.Count > 0);
        }

        public static void OnSceneLoaded() => Scan();

        public static void Tick()
        {
            if (_swap is null || !_swap.HasWork || Time.unscaledTime < _next) return;
            Scan();
        }

        private static void Scan()
        {
            if (_swap is null || !_swap.HasWork) return;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var replacedAny = false;
            try
            {
                var names = new List<string>();
                foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (material == null || !_swap.FirstLook(material.GetInstanceID())) continue; // before any slot is read
                    names.Clear();
                    material.GetTexturePropertyNames(names);
                    foreach (var property in names)
                    {
                        var texture = material.GetTexture(property);
                        if (texture == null) continue;
                        var textureName = texture.name;
                        if (!FrameworkMod.Replacements.TryGet(textureName, out var replacement)) continue;
                        var kind = MaterialSwap.KindOf(property);
                        var replaced = TextureCache.Get(replacement, kind, TextureCache.IsSrgb(texture, kind), pin: true); // on a game material: kept for good
                        if (replaced == null) continue;
                        material.SetTexture(property, replaced);
                        replacedAny = true;
                        if (Announced.Add(textureName)) FrameworkMod.Log.Msg($"Replaced {textureName} on game materials ({replacement.ModId}).");
                    }
                }
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning("Texture replacements on objects could not be applied this time: " + ex.Message);
            }
            // While objects are still arriving, soon again; and loading a mod's texture is not what a scan costs.
            _next = Time.unscaledTime + (float)MaterialSwap.WaitAfter(replacedAny ? 0 : timer.Elapsed.TotalSeconds);
        }
    }
}
