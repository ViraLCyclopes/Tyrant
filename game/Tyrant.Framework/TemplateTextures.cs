using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>Opt-in. Supply a private variation to PK before it compares or requests texture references.
    /// The six mandatory users are still allocated and disposed by PK. Covered slots share a provider.</summary>
    internal static class TemplateTextures
    {
        private sealed class Binding
        {
            public Component Animal = null!;
            public object Skin = null!;
            public bool Male;
            public ScriptableObject Source = null!, Copy = null!;
            public List<string>? Pending;
        }

        private static readonly Dictionary<int, Binding> Active = new Dictionary<int, Binding>();
        private static readonly List<int> Gone = new List<int>();
        private static readonly Dictionary<(ScriptableObject, int, int), ScriptableObject> Copies = new();
        private static readonly HashSet<string> Logged = new(StringComparer.Ordinal);
        private static FieldInfo[] _maps = Array.Empty<FieldInfo>();
        private static PropertyInfo _key = null!;
        private static MethodInfo _valid = null!;
        private static PropertyInfo _handle = null!;
        private static MethodInfo _running = null!;
        private static bool _failed;

        public static void Install(HarmonyLib.Harmony harmony, Type visuals)
        {
            try
            {
                if (!File.Exists(Path.Combine(FrameworkMod.TyrantDirectory, "lean-textures.flag"))) return;
                var method = AccessTools.DeclaredMethod(visuals, "SetAnimalVisuals");
                if (method == null || !method.IsStatic || method.GetParameters() is not { Length: 5 } args
                    || args[0].ParameterType.FullName != "PrehistoricKingdom.IAnimal" || args[4].ParameterType != typeof(bool)
                    || args[4].Name != "loadTextures") throw new MissingMethodException("SetAnimalVisuals signature changed");
                _handle = args[0].ParameterType.GetProperty("TextureLoadCoroutineHandle")
                    ?? throw new MissingMemberException("IAnimal.TextureLoadCoroutineHandle");
                _running = AccessTools.TypeByName("Utility.Coroutines.PKCoroutines")?.GetMethod("IsRunning",
                    BindingFlags.Static | BindingFlags.Public, null, new[] { _handle.PropertyType.MakeByRefType() }, null)
                    ?? throw new MissingMethodException("PKCoroutines.IsRunning");
                var variation = AccessTools.TypeByName("PrehistoricKingdom.AnimalSkinVariationAsset");
                _maps = TemplateTexturePlan.Slots.Select(slot =>
                {
                    var field = (slot.StartsWith("infant", StringComparison.Ordinal) ? slot : "adult" + char.ToUpperInvariant(slot[0]) + slot.Substring(1)) + "Map";
                    return variation?.GetField(field) ?? throw new MissingFieldException(field);
                }).ToArray();
                var reference = _maps[0].FieldType;
                if (_maps.Any(f => f.FieldType != reference)) throw new InvalidOperationException("Texture reference types differ");
                _key = reference.GetProperty("RuntimeKey") ?? throw new MissingMemberException("RuntimeKey");
                _valid = reference.GetMethod("RuntimeKeyIsValid", Type.EmptyTypes) ?? throw new MissingMethodException("RuntimeKeyIsValid");
                harmony.Patch(method, transpiler: new HarmonyMethod(typeof(TemplateTextures), nameof(SelectVariation)));
                FrameworkMod.Log.Msg("Lean textures enabled for added skins. Pattern and fur maps stay native.");
            }
            catch (Exception ex) { Warn(ex); }
        }

        // Both branches enter after PK sets CurrentSkinIDX. Leave the database and the shared variation untouched.
        private static IEnumerable<CodeInstruction> SelectVariation(IEnumerable<CodeInstruction> instructions)
        {
            var select = AccessTools.Method(typeof(TemplateTextures), nameof(Choose));
            int male = 0, female = 0;
            bool indexed = false;
            foreach (var ins in instructions)
            {
                yield return ins;
                if (ins.operand is MethodInfo method && method.Name == "set_CurrentSkinIDX") indexed = true;
                if (!indexed || ins.opcode != OpCodes.Ldfld || !(ins.operand is FieldInfo field)
                    || field.DeclaringType?.FullName != "PrehistoricKingdom.AnimalSkinData"
                    || field.FieldType.FullName != "PrehistoricKingdom.AnimalSkinVariationAsset") continue;
                if (field.Name == "maleVariationData") male++;
                else if (field.Name == "femaleVariationData") female++;
                else continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(field.Name == "maleVariationData" ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Ldarga_S, (byte)4);
                yield return new CodeInstruction(OpCodes.Call, select);
                yield return new CodeInstruction(OpCodes.Castclass, field.FieldType);
            }
            if (male != 1 || female != 1) throw new MissingFieldException("Unexpected skin selection in SetAnimalVisuals");
        }

        private static object Choose(object original, object animal, bool male, ref bool loadTextures)
        {
            if (!(animal is Component owner) || owner == null) return original;
            try
            {
                var id = owner.GetInstanceID();
                var skin = AnimalTexturePatch.CurrentSkin(animal);
                if (Active.TryGetValue(id, out var old))
                {
                    // Reuse the same references for mutations. Never take the colour-only shortcut across
                    // two different skins that happen to share the same reduced set of native keys.
                    if (old.Pending == null && ReferenceEquals(old.Animal, owner) && ReferenceEquals(old.Skin, skin)
                        && old.Male == male && ReferenceEquals(old.Source, original) && old.Copy != null) return old.Copy;
                    Active.Remove(id);
                    loadTextures = true;
                }
                if (!(original is ScriptableObject source) || source == null
                    || !SkinsModule.TryGet(skin, out var mod, out var entry, out var directory)) return original;
                var inherited = SkinsModule.TryGetInherited(skin, out var parent, out var baseEntry, out var baseDir);
                var pending = new List<string>();
                bool Loaded(string slot, string modId, SkinEntry layer, string path)
                {
                    var files = male ? layer.Male : layer.Female;
                    return files != null && files.TryGetValue(slot, out var file)
                        && AnimalTexturePatch.LoadSlot(modId, layer, path, slot, file, pending, false) != null;
                }
                var keys = new string[_maps.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    var reference = _maps[i].GetValue(source);
                    if (reference == null || !(_valid.Invoke(reference, null) is true)
                        || !(_key.GetValue(reference, null) is string key)) return original;
                    keys[i] = key;
                }
                var plan = TemplateTexturePlan.Create(keys, slot => Loaded(slot, mod, entry, directory)
                    || (inherited && Loaded(slot, parent, baseEntry, baseDir)));
                if (plan == null) return original;
                var cacheKey = (source, plan.Anchor, plan.RedirectMask);
                if (!Copies.TryGetValue(cacheKey, out var copy) || copy == null)
                {
                    copy = UnityEngine.Object.Instantiate(source);
                    try
                    {
                        var anchor = _maps[plan.Anchor].GetValue(copy);
                        for (int i = 0; i < keys.Length; i++)
                            if (plan.Redirect(i)) _maps[i].SetValue(copy, anchor);
                        Copies[cacheKey] = copy;
                    }
                    catch { UnityEngine.Object.Destroy(copy); throw; }
                }
                var label = entry.Key(mod) + (male ? " male" : " female");
                if (Logged.Add(label))
                    FrameworkMod.Log.Msg($"Lean textures {label}: {plan.Before} to {plan.After} distinct required template keys.");
                Active[id] = new Binding { Animal = owner, Skin = skin!, Male = male, Source = source, Copy = copy, Pending = pending };
                loadTextures = true;
                return copy;
            }
            catch (Exception ex) { Warn(ex); return original; }
        }

        // Bridge the async request to TextureCache.Hold, without releasing the previously displayed skin.
        public static void KeepPending(TextureLeases leases, double now)
        {
            if (Active.Count == 0) return;
            Gone.Clear();
            foreach (var pair in Active)
            {
                var binding = pair.Value;
                if (binding.Animal == null) Gone.Add(pair.Key);
                else if (binding.Pending != null)
                {
                    // Cancelled or failed loads may never reach the assignment postfix.
                    try
                    {
                        var handle = _handle.GetValue(binding.Animal, null);
                        if (_running.Invoke(null, new[] { handle }) is false)
                        {
                            Gone.Add(pair.Key);
                            continue;
                        }
                    }
                    catch (Exception ex) { Warn(ex); }
                    foreach (var key in binding.Pending) leases.Touch(key, now);
                }
            }
            foreach (var id in Gone) Active.Remove(id);
        }

        public static void Assigned(object animal, object variation)
        {
            if (Active.Count == 0 || !(animal is Component owner) || owner == null) return;
            var id = owner.GetInstanceID();
            if (!Active.TryGetValue(id, out var binding)) return;
            if (ReferenceEquals(binding.Copy, variation)) binding.Pending = null;
            else Active.Remove(id);
        }

        public static void Release(Component owner)
        {
            if (Active.Count != 0) Active.Remove(owner.GetInstanceID());
        }

        private static void Warn(Exception ex)
        {
            if (_failed) return;
            _failed = true;
            FrameworkMod.Log.Warning("Lean textures fell back to the original variation: " + ex.GetBaseException().Message);
        }
    }
}
