using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Runs after the game puts an animal's skin textures on (AnimalVisuals.AssignTexturesAndSetMaterialVariation) and swaps
    /// every slot whose texture a mod replaces. It edits the property block the way the game's own edit scope does: read it
    /// from the first LOD renderer, write it to every LOD.
    /// </summary>
    internal static class AnimalTexturePatch
    {
        private const string TypeName = "PrehistoricKingdom.AnimalVisuals";
        private const string MethodName = "AssignTexturesAndSetMaterialVariation";
        private const string VariationName = "SetAnimalMaterialVariation";
        /// <summary>The two slots SetAnimalMaterialVariation writes (every other texture only changes in the full setup).</summary>
        private static readonly string[] PatternSlots = { "pattern", "infantPattern" };

        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        /// <summary>The cache keys of the mod textures the animal being dressed wears (TextureCache frees what nobody wears).</summary>
        private static readonly List<string> Held = new List<string>();
        /// <summary>The shader properties the animal's skin has set so far: what lies under them is not loaded, nor held.</summary>
        private static readonly HashSet<string> Covered = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Announced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The game is in its full setup, which calls SetAnimalMaterialVariation itself: Postfix sets every slot after it.</summary>
        private static bool _inFullSetup;
        private static readonly Dictionary<Type, PropertyInfo?> LodsProperty = new Dictionary<Type, PropertyInfo?>();
        private static readonly Dictionary<Type, PropertyInfo?> SkinDataProperty = new Dictionary<Type, PropertyInfo?>();
        private static readonly Dictionary<Type, PropertyInfo?> SexProperty = new Dictionary<Type, PropertyInfo?>();

        public static void Apply(HarmonyLib.Harmony harmony)
        {
            try
            {
                var type = AccessTools.TypeByName(TypeName);
                var method = type == null ? null : AccessTools.Method(type, MethodName);
                if (method == null)
                {
                    FrameworkMod.Log.Error($"{TypeName}.{MethodName} was not found (game updated?); texture replacements, added skins' textures, model replacements and animal events are off.");
                    return;
                }
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(AnimalTexturePatch), nameof(BeforeFullSetup)),
                    postfix: new HarmonyMethod(typeof(AnimalTexturePatch), nameof(Postfix)),
                    finalizer: new HarmonyMethod(typeof(AnimalTexturePatch), nameof(AfterFullSetup)));
                var variation = AccessTools.Method(type, VariationName);
                if (variation == null)
                    FrameworkMod.Log.Warning($"{TypeName}.{VariationName} was not found (game updated?); picking a mutation or moving a colour slider in the Nursery shows the game's pattern map on modded skins.");
                else // first: a look's masks made from the pattern map (MaterialsModule's postfix) read the mod's
                    harmony.Patch(variation, postfix: new HarmonyMethod(typeof(AnimalTexturePatch), nameof(AfterVariation)) { priority = Priority.First });
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error($"{TypeName}.{MethodName} could not be patched (game updated?); texture replacements, added skins' textures and animal events are off: {ex.GetBaseException().Message}");
            }
        }

        private static void BeforeFullSetup() => _inFullSetup = true;

        // A finalizer, so a setup that throws does not leave the flag on.
        private static void AfterFullSetup() => _inFullSetup = false;

        /// <summary>
        /// The Nursery's mutation buttons and colour sliders do not load the skin again: the game only calls
        /// SetAnimalMaterialVariation, which puts its own pattern maps back. The mod's go on again. The animal holds them since
        /// its full setup (a change of skin or sex always runs that), so no lease is taken here.
        /// </summary>
        private static void AfterVariation(object __0)
        {
            if (_inFullSetup || __0 == null) return;
            try
            {
                RestorePatterns(__0);
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error("A modded skin's pattern map could not be put back after a mutation or colour change: " + ex.Message);
            }
        }

        private static void RestorePatterns(object animal)
        {
            var skinData = Read(SkinDataProperty, animal, "SkinData");
            var addedSkin = SkinsModule.TryGet(skinData, out var modId, out var entry, out var directory);
            if (!addedSkin && FrameworkMod.Replacements.Count == 0) return;
            var renderers = Lods(animal);
            if (renderers.Count == 0) return;
            renderers[0].GetPropertyBlock(Block);
            var changed = false;
            Covered.Clear();
            if (addedSkin)
            {
                var male = string.Equals(Read(SexProperty, animal, "Sex")?.ToString(), "Male", StringComparison.Ordinal);
                changed = SetSkinTextures(modId, entry, directory, male, held: null, pin: false, PatternSlots);
                if (SkinsModule.TryGetInherited(skinData, out var baseModId, out var baseEntry, out var baseDirectory))
                    changed |= SetSkinTextures(baseModId, baseEntry, baseDirectory, male, held: null, pin: false, PatternSlots);
            }
            foreach (var slot in PatternSlots)
            {
                var property = SkinSlotNames.Property(slot);
                if (Covered.Contains(property)) continue;
                var current = Block.GetTexture(property);
                if (current == null || !FrameworkMod.Replacements.TryGet(current.name, out var replacement)) continue;
                var texture = TextureCache.Get(replacement, SkinSlotNames.KindOf(slot), TextureCache.IsSrgb(current, SkinSlotNames.KindOf(slot)));
                if (texture == null || ReferenceEquals(texture, current)) continue;
                Block.SetTexture(property, texture);
                changed = true;
            }
            if (changed)
                foreach (var renderer in renderers) renderer.SetPropertyBlock(Block);
        }

        // __0: the animal (the extension method's 'this IAnimal'). Not object[] __args: HarmonyX writes the arguments back after
        // such a postfix, and the game's 'in' textures are the animal's own, so its current skin data would be undone.
        private static void Postfix(object __0)
        {
            try
            {
                var animal = __0;
                if (animal == null) return;
                ReplaceTextures(animal);
                if (animal is Component component)
                    foreach (var mod in FrameworkMod.CodeMods)
                        FrameworkMod.Safe(mod, m => m.OnAnimalSpawned(component), nameof(TyrantMod.OnAnimalSpawned));
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error("Texture replacement failed for one animal; it keeps its vanilla look: " + ex.Message);
            }
        }

        private static void ReplaceTextures(object animal)
        {
            var renderers = Lods(animal);
            if (renderers.Count == 0) return;
            var addedSkin = SkinsModule.TryGet(Read(SkinDataProperty, animal, "SkinData"), out var modId, out var entry, out var directory);

            // A replaced model first (the skin's, else the species'); the property block below then goes onto the new mesh.
            ModelModule.Apply(animal, renderers, addedSkin ? entry.Key(modId) : null);

            renderers[0].GetPropertyBlock(Block);
            var changed = false;
            Held.Clear();
            Covered.Clear();

            // An added skin: its PNGs for the animal's sex. Slots it does not provide show the skin under it (a skin based on a
            // species' starting skin wears that skin's PNGs there), then the replacements below, then the game's textures.
            // From the top down, so nothing is loaded and held for an animal that does not show it.
            if (addedSkin)
            {
                var male = string.Equals(Read(SexProperty, animal, "Sex")?.ToString(), "Male", StringComparison.Ordinal);
                var skinData = Read(SkinDataProperty, animal, "SkinData");
                var pin = !(animal is Component);
                if (SetSkinTextures(modId, entry, directory, male, Held, pin))
                {
                    changed = true;
                    if (Announced.Add(entry.Key(modId) + (male ? "|male" : "|female")))
                        FrameworkMod.Log.Msg($"skin {entry.Key(modId)} ({(male ? "male" : "female")}) on {NameOf(animal)}");
                }
                if (SkinsModule.TryGetInherited(skinData, out var baseModId, out var baseEntry, out var baseDirectory))
                    changed |= SetSkinTextures(baseModId, baseEntry, baseDirectory, male, Held, pin);
            }

            // Replacements of vanilla textures, by texture name.
            if (FrameworkMod.Replacements.Count > 0)
            {
                foreach (var slot in TextureSlots.All)
                {
                    if (Covered.Contains(slot.Property)) continue;
                    var current = Block.GetTexture(slot.Property);
                    if (current == null || !FrameworkMod.Replacements.TryGet(current.name, out var replacement)) continue;
                    // Without a Component to follow, the texture is kept for good.
                    var texture = TextureCache.Get(replacement, slot.Kind, TextureCache.IsSrgb(current, slot.Kind), Held, pin: !(animal is Component));
                    if (texture == null || ReferenceEquals(texture, current)) continue;
                    Block.SetTexture(slot.Property, texture);
                    changed = true;
                    if (Announced.Add(replacement.Texture + "|" + slot.Property))
                        FrameworkMod.Log.Msg($"replaced {replacement.Texture} ({slot.Property}) on {NameOf(animal)} ({replacement.ModId})");
                }
            }

            if (changed)
                foreach (var renderer in renderers) renderer.SetPropertyBlock(Block);
            // What this animal wears from now on; the textures of the skin it wore before are let go.
            if (animal is Component wearer && wearer != null) TextureCache.Hold(wearer, Held);
            // The game's variation hook (looks) ran before this postfix: a look's fur masks go back over the skin's.
            if (changed && addedSkin) MaterialsModule.AfterSkinTextures(animal);
        }

        /// <summary>
        /// A skin's PNGs for one sex onto Block (only those in <paramref name="only"/>, when given), except where a layer above has
        /// one (<see cref="Covered"/>); true when it set any.
        /// </summary>
        private static bool SetSkinTextures(string modId, SkinEntry entry, string directory, bool male, List<string>? held, bool pin, string[]? only = null)
        {
            var files = male ? entry.Male : entry.Female;
            if (files == null) return false;
            var any = false;
            foreach (var pair in files)
            {
                if (only != null && Array.IndexOf(only, pair.Key) < 0) continue;
                var property = SkinSlotNames.Property(pair.Key);
                if (Covered.Contains(property)) continue;
                var path = Path.Combine(directory, pair.Value);
                if (!ModPaths.IsInside(path, directory)) continue;
                var texture = TextureCache.Get(new Replacement(modId, $"{entry.Key(modId)}:{pair.Key}", Path.GetFullPath(path)), SkinSlotNames.KindOf(pair.Key), SkinSlotNames.IsSrgb(pair.Key), held, pin);
                if (texture == null) continue;
                Block.SetTexture(property, texture);
                Covered.Add(property); // only once loaded: a PNG that fails leaves the layer under it showing
                any = true;
            }
            return any;
        }

        private static object? Read(Dictionary<Type, PropertyInfo?> cache, object target, string name)
        {
            var type = target.GetType();
            if (!cache.TryGetValue(type, out var property)) cache[type] = property = AccessTools.Property(type, name);
            return property?.GetValue(target, null);
        }

        /// <summary>IAnimal.Lods (VList&lt;SkinnedMeshRenderer&gt;), read by reflection so the repo needs no game assemblies.</summary>
        private static List<Renderer> Lods(object animal)
        {
            var type = animal.GetType();
            if (!LodsProperty.TryGetValue(type, out var property)) LodsProperty[type] = property = AccessTools.Property(type, "Lods");
            var renderers = new List<Renderer>();
            if (property?.GetValue(animal, null) is IEnumerable items)
                foreach (var item in items)
                    if (item is Renderer renderer && renderer != null) renderers.Add(renderer);
            return renderers;
        }

        private static string NameOf(object animal) => animal is Component c && c != null ? c.gameObject.name : animal.GetType().Name;
    }
}
