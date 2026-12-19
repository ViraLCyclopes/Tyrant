using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;
using LightingSettings = Tyrant.Framework.Core.LightingSettings;

namespace Tyrant.Framework
{
    /// <summary>
    /// Lighting profiles (translucency, fur sheen; the December 2026 update): the mods' lighting blocks become game
    /// AnimalLightingProfile objects on BaseAnimalData.lightingProfile and AnimalSkinData.lightingProfile. Game profiles are never
    /// changed; Tyrant's own come from a pool, so equal values share one of the game's 15 slots and live editing changes one
    /// profile in place. Nothing is patched: the game reads these fields when it sets an animal's skin.
    /// </summary>
    internal static class LightingModule
    {
        private const string NoType = "This game version has no lighting profiles; lighting settings are skipped.";
        private const string Fields = "furSheen sheenIntensity sheenSharpness translucency viewDependency";

        private static Type? _profileType, _speciesType, _skinType;
        private static readonly Dictionary<string, FieldInfo> ValueFields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
        private static FieldInfo? _colourField, _speciesField, _skinField;
        private static MethodInfo? _refresh, _slotOf;
        private static FieldInfo? _slotTable; // AnimalLightingProfiles.profiles: the game's slots (never freed during a run)
        private static int _propertyId;
        private static Func<object?>? _instance, _animals;

        private static LightingTable _table = LightingTable.Build(Array.Empty<LoadedMod>(), out _);
        private static LightingPool<ScriptableObject>? _pool;
        private static bool _done;
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

        // The game's own profile of every species and skin, read before Tyrant first changes it: re-applying starts from these.
        private static readonly Dictionary<object, object?> OriginalSpecies = new Dictionary<object, object?>(ReferenceComparer.Instance);
        private static readonly Dictionary<object, object?> OriginalSkins = new Dictionary<object, object?>(ReferenceComparer.Instance);
        private static readonly HashSet<object> SpeciesData = new HashSet<object>(ReferenceComparer.Instance);

        // The look editor's unsaved fork: where it was put and what was there before.
        private static (object Target, FieldInfo Field, ScriptableObject Fork, object? Before)? _live;

        // Each species or skin edited live keeps its fork for the whole run: a Reset and a new edit reuse it (a slot is never freed).
        private static readonly Dictionary<object, ScriptableObject> Forks = new Dictionary<object, ScriptableObject>(ReferenceComparer.Instance);

        public static bool Available => _profileType != null;

        // The profiles species and skins wear now (and the live fork): with the game's table, the slots in use or about to be.
        private static readonly HashSet<object> Worn = new HashSet<object>(ReferenceComparer.Instance);
        private static LightingLiveEdit<ScriptableObject>? _edit;

        /// <summary>The game's slot table plus what is worn and not in it yet: never fewer than the game really uses.</summary>
        public static int SlotsInUse => !Available ? 0
            : LightingSlots.InUse(_slotTable?.GetValue(null) is Array table ? table.Cast<object?>() : Array.Empty<object?>(), Worn);

        public static IReadOnlyList<(string Asset, string Name)> Presets =>
            GameProfiles().Keys.OrderBy(n => n, StringComparer.Ordinal).Select(n => (n, PlainName(n))).ToList();

        public static string PlainName(string asset) => LightingFields.PlainName(asset);

        public static void Start(IReadOnlyList<LoadedMod> mods)
        {
            try
            {
                _profileType = AccessTools.TypeByName("PrehistoricKingdom.AnimalLightingProfile");
                if (_profileType == null)
                {
                    FrameworkMod.Log.Msg(NoType);
                    return;
                }
                foreach (var name in Fields.Split(' '))
                    ValueFields[name] = AccessTools.Field(_profileType, name) ?? throw new MissingFieldException(_profileType.Name, name);
                _colourField = AccessTools.Field(_profileType, "translucencyColor") ?? throw new MissingFieldException(_profileType.Name, "translucencyColor");
                _speciesType = AccessTools.TypeByName("PrehistoricKingdom.BaseAnimalData") ?? throw new TypeLoadException("BaseAnimalData");
                _skinType = AccessTools.TypeByName("PrehistoricKingdom.AnimalSkinData") ?? throw new TypeLoadException("AnimalSkinData");
                _speciesField = AccessTools.Field(_speciesType, "lightingProfile") ?? throw new MissingFieldException("BaseAnimalData", "lightingProfile");
                _skinField = AccessTools.Field(_skinType, "lightingProfile") ?? throw new MissingFieldException("AnimalSkinData", "lightingProfile");
                var profiles = AccessTools.TypeByName("PrehistoricKingdom.AnimalLightingProfiles") ?? throw new TypeLoadException("AnimalLightingProfiles");
                _refresh = AccessTools.Method(profiles, "Refresh", new[] { _profileType }) ?? throw new MissingMethodException("AnimalLightingProfiles", "Refresh");
                _slotOf = AccessTools.Method(profiles, "SlotOf", new[] { _speciesType, typeof(int) }) ?? throw new MissingMethodException("AnimalLightingProfiles", "SlotOf");
                var shaderData = AccessTools.TypeByName("PrehistoricKingdom.AnimalShaderData") ?? throw new TypeLoadException("AnimalShaderData");
                _propertyId = AccessTools.Field(shaderData, "LightingProfileID")?.GetValue(null) is int id ? id : Shader.PropertyToID("_LightingProfile");
                var persistent = AccessTools.TypeByName("PrehistoricKingdom.PKPersistentData") ?? throw new TypeLoadException("PKPersistentData");
                _instance = StaticGetter(persistent, "Instance");
                _animals = StaticGetter(persistent, "Animals");
                _slotTable = AccessTools.Field(profiles, "profiles"); // null: slots are counted from what is worn only
                if (_slotTable == null) FrameworkMod.Log.Warning("AnimalLightingProfiles.profiles was not found (game updated?); the lighting slot count only counts what species and skins wear.");
                _pool = new LightingPool<ScriptableObject>(Create, Write);
                _edit = new LightingLiveEdit<ScriptableObject>(_pool, Read, p => _refresh!.Invoke(null, new object[] { p }));
                Build(mods);
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error("Lighting profiles could not be set up; lighting settings are skipped: " + ex.Message);
                _profileType = null;
            }
        }

        /// <summary>Once the animal database exists and species and skins were added: applies the lighting once.</summary>
        public static void Tick()
        {
            if (_done || !Available) return;
            if (!SpeciesModule.RegistrationSettled || !SkinsModule.Done) return;
            var database = Database();
            if (database == null) return;
            _done = true;
            Safe(() => Apply(database));
        }

        /// <summary>After a look was saved: the folders were read again (MaterialsModule.Reload), so the lighting is applied again.</summary>
        public static void Reload(IReadOnlyList<LoadedMod> mods)
        {
            if (!Available) return;
            Safe(() =>
            {
                if (_live is { } live)
                {
                    _pool!.Share(live.Fork); // the saved values reuse the profile they were edited on
                    _edit!.Keep();
                }
                _live = null;
                Build(mods);
                if (_done && Database() is { } database)
                {
                    Apply(database);
                    Reapply(MaterialsModule.LoadedAnimalsList());
                }
            });
        }

        /// <summary>The values an animal of this species and skin shows now; null when it has no profile.</summary>
        public static LightingValues? ValuesOf(object speciesData, int skinIndex) =>
            Effective(speciesData, skinIndex) is ScriptableObject profile ? Read(profile) : null;

        public static string? ProfileNameOf(object speciesData, int skinIndex) => (Effective(speciesData, skinIndex) as ScriptableObject)?.name;

        /// <summary>A game profile's values by its asset name; null when the game has none.</summary>
        public static LightingValues? PresetValues(string asset) => GameProfiles().TryGetValue(asset, out var p) ? Read(p) : null;

        /// <summary>A species' own (base) lighting values; null when it has no profile or is unknown.</summary>
        public static LightingValues? SpeciesValues(string speciesId)
        {
            var data = SpeciesData.FirstOrDefault(d => string.Equals(IdOf(d), speciesId, StringComparison.OrdinalIgnoreCase));
            return data != null && _speciesField!.GetValue(data) is ScriptableObject p && p != null ? Read(p) : null;
        }

        /// <summary>Species ids that have a lighting profile, sorted: the "Like species" choices.</summary>
        public static IReadOnlyList<string> SpeciesWithLighting() =>
            SpeciesData.Where(d => _speciesField!.GetValue(d) is ScriptableObject p && p != null).Select(IdOf).OfType<string>()
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>
        /// Gives the scope (Whole species, or the skin) its own profile to edit live, starting from what it shows now; null with
        /// <paramref name="refused"/> set when the game's table is full. A second call for the same target returns the same fork.
        /// </summary>
        public static ScriptableObject? Fork(LookScope scope, object speciesData, int skinIndex, out string? refused)
        {
            refused = null;
            if (!Available || scope == LookScope.Animal) return null;
            var (target, field) = scope == LookScope.Species ? (speciesData, _speciesField!) : (SkinAt(speciesData, skinIndex), _skinField!);
            if (target == null) return null;
            if (_live is { } live && ReferenceEquals(live.Target, target)) return live.Fork;
            ClearLive();
            var start = ValuesOf(speciesData, skinIndex) ?? LightingValues.GameDefaults();
            if (!Forks.TryGetValue(target, out var fork))
            {
                if (SlotsInUse >= LightingSlots.Usable)
                {
                    refused = "No free lighting slot: the game has room for 15 lighting profiles and all are in use. Use a preset, or give this the same values as another skin.";
                    return null;
                }
                fork = _pool!.Fork(start);
                Forks[target] = fork;
            }
            _edit!.Begin(fork); // remembers its values now: discarding writes them back (after a save the owner may wear this very profile)
            _pool!.Write(fork, start);
            _live = (target, field, fork, field.GetValue(target));
            field.SetValue(target, fork);
            Worn.Add(fork);
            return fork;
        }

        /// <summary>Changes a forked profile's values and the game's table entry (no new profile, no new slot).</summary>
        public static void WriteLive(ScriptableObject profile, LightingValues values)
        {
            if (!Available) return;
            _pool!.Write(profile, values);
            _refresh!.Invoke(null, new object[] { profile });
        }

        /// <summary>Back to the resolved lighting (Reset, a failure, leaving the park). The fork keeps its slot for this run.</summary>
        public static void ClearLive()
        {
            if (!(_live is { } live)) return;
            live.Field.SetValue(live.Target, live.Before);
            _live = null;
            _edit!.Discard();
        }

        /// <summary>Sets each animal's _LightingProfile to the slot of what its species and skin use now.</summary>
        public static void Reapply(IEnumerable<object> animals)
        {
            if (!Available) return;
            foreach (var animal in animals)
                Safe(() =>
                {
                    if (!(animal is Component component) || component == null) return;
                    var data = AccessTools.Property(animal.GetType(), "BaseData")?.GetValue(animal, null);
                    var index = AccessTools.Property(animal.GetType(), "CurrentSkinIDX")?.GetValue(animal, null) is int i ? i : 0;
                    if (data == null || !(_slotOf!.Invoke(null, new[] { data, (object)index }) is int slot)) return;
                    foreach (var renderer in component.GetComponentsInChildren<Renderer>(true))
                    {
                        renderer.GetPropertyBlock(Block);
                        Block.SetFloat(_propertyId, slot);
                        renderer.SetPropertyBlock(Block);
                    }
                });
        }

        // ---- applying ----

        private static void Build(IReadOnlyList<LoadedMod> mods)
        {
            _table = LightingTable.Build(mods, out var messages);
            foreach (var message in messages) FrameworkMod.Log.Warning(message);
        }

        private static void Apply(object database)
        {
            // Park and vivarium species (AllAnimalDataAssets); an older game has only the park list.
            var all = AccessTools.Property(database.GetType(), "AllAnimalDataAssets")?.GetValue(database, null) as IList;
            if (!((all ?? AccessTools.Field(database.GetType(), "AnimalDataAssets")?.GetValue(database)) is IList list)) return;
            var game = GameProfiles();
            var warnings = new List<string>();
            var resolved = new Dictionary<string, LightingChoice>(StringComparer.OrdinalIgnoreCase);
            var customOwners = new List<string>();
            var assigned = new HashSet<object>(ReferenceComparer.Instance);
            if (_live is { } fork) assigned.Add(fork.Fork);
            LightingChoice? Preset(string name) => game.TryGetValue(name, out var p) ? LightingChoice.Game(name, Read(p)) : null;
            LightingChoice? SpeciesChoice(string id) => resolved.TryGetValue(id, out var c) ? c : null;

            var species = list.Cast<object>().Where(d => d != null && _speciesType!.IsInstanceOfType(d)).ToList();
            foreach (var data in species)
            {
                SpeciesData.Add(data);
                if (!OriginalSpecies.ContainsKey(data)) OriginalSpecies[data] = _speciesField!.GetValue(data);
                if (IdOf(data) is string id && !resolved.ContainsKey(id)) resolved[id] = ChoiceOf(OriginalSpecies[data]);
            }
            // Blocks that start from another species last, so they see that species' own result.
            foreach (var data in species.OrderBy(d => IdOf(d) is string id && _table.Species(id)?.From?.Species != null ? 1 : 0))
            {
                var id = IdOf(data);
                if (id == null) continue;
                var below = ChoiceOf(OriginalSpecies[data]);
                var choice = LightingResolver.Resolve(_table.Species(id), below, Preset, SpeciesChoice, $"Species \"{id}\"", warnings);
                var final = choice.Kind == LightingChoiceKind.Unchanged ? below : choice;
                _speciesField!.SetValue(data, ProfileFor(final, OriginalSpecies[data], game));
                resolved[id] = final;
                if (final.Kind == LightingChoiceKind.Custom) customOwners.Add($"species {id}");
                if (_speciesField.GetValue(data) is object p) assigned.Add(p);

                if (!(AccessTools.Field(data.GetType(), "skinsData")?.GetValue(data) is IList skins)) continue;
                foreach (var skin in skins)
                {
                    if (skin == null) continue;
                    if (!OriginalSkins.ContainsKey(skin)) OriginalSkins[skin] = _skinField!.GetValue(skin);
                    var (block, label) = SkinBlock(skin, id);
                    var skinChoice = LightingResolver.Resolve(block, final, Preset, SpeciesChoice, label, warnings);
                    object? profile = skinChoice.Kind switch
                    {
                        LightingChoiceKind.Unchanged => OriginalSkins[skin],
                        LightingChoiceKind.FollowSpecies => null,
                        _ => ProfileFor(skinChoice, OriginalSkins[skin], game),
                    };
                    _skinField!.SetValue(skin, profile);
                    if (skinChoice.Kind == LightingChoiceKind.Custom) customOwners.Add(label);
                    if (profile != null) assigned.Add(profile);
                }
            }
            foreach (var warning in warnings) FrameworkMod.Log.Warning(warning);
            Worn.Clear();
            Worn.UnionWith(assigned);
            var used = SlotsInUse;
            FrameworkMod.Log.Msg(LightingSlots.Line(used));
            if (LightingSlots.Warning(used, customOwners) is string tooMany) FrameworkMod.Log.Warning(tooMany);
        }

        private static (LightingSettings? Block, string Label) SkinBlock(object skin, string speciesId)
        {
            if (SkinsModule.TryGet(skin, out var modId, out var entry, out _))
                return (_table.Skin(entry.Key(modId)), $"skin {entry.Key(modId)}");
            var name = AccessTools.Field(skin.GetType(), "skinName")?.GetValue(skin) as string;
            return string.IsNullOrEmpty(name) ? (null, "") : (_table.VanillaSkin(speciesId, name!), $"skin {speciesId}/{name}");
        }

        private static object? ProfileFor(LightingChoice choice, object? original, Dictionary<string, ScriptableObject> game) => choice.Kind switch
        {
            LightingChoiceKind.NoProfile => null,
            LightingChoiceKind.Game => game.TryGetValue(choice.Profile!, out var p) ? p : original,
            LightingChoiceKind.Custom => _pool!.Shared(choice.Values!),
            _ => original,
        };

        private static LightingChoice ChoiceOf(object? profile) =>
            profile is ScriptableObject p && p != null ? LightingChoice.Game(p.name, Read(p)) : LightingChoice.NoProfile;

        private static object? Effective(object speciesData, int skinIndex)
        {
            if (!Available) return null;
            var skin = SkinAt(speciesData, skinIndex);
            var own = skin == null ? null : _skinField!.GetValue(skin) as UnityEngine.Object;
            return own != null ? own : _speciesField!.GetValue(speciesData);
        }

        private static object? SkinAt(object speciesData, int index) =>
            AccessTools.Field(speciesData.GetType(), "skinsData")?.GetValue(speciesData) is IList skins && index >= 0 && index < skins.Count ? skins[index] : null;

        private static string? IdOf(object data) => AccessTools.Field(data.GetType(), "speciesID")?.GetValue(data) as string;

        /// <summary>The game's own profiles by name (never Tyrant's).</summary>
        private static Dictionary<string, ScriptableObject> GameProfiles()
        {
            var result = new Dictionary<string, ScriptableObject>(StringComparer.Ordinal);
            if (!Available) return result;
            foreach (var found in Resources.FindObjectsOfTypeAll(_profileType!))
                if (found is ScriptableObject p && !p.name.StartsWith("Tyrant ", StringComparison.Ordinal) && !result.ContainsKey(p.name)) result[p.name] = p;
            return result;
        }

        private static ScriptableObject Create(LightingValues values)
        {
            var profile = ScriptableObject.CreateInstance(_profileType!);
            profile.name = "Tyrant " + values.Key();
            profile.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Write(profile, values);
            return profile;
        }

        private static void Write(ScriptableObject profile, LightingValues values)
        {
            foreach (var pair in ValueFields) pair.Value.SetValue(profile, values.Get(pair.Key));
            var c = values.TranslucencyColor;
            _colourField!.SetValue(profile, new Color(c.R, c.G, c.B, 1f));
        }

        private static LightingValues Read(ScriptableObject profile)
        {
            var values = LightingValues.GameDefaults();
            foreach (var pair in ValueFields)
                if (pair.Value.GetValue(profile) is float f) values.Set(pair.Key, f);
            if (_colourField!.GetValue(profile) is Color c) values.TranslucencyColor = new Rgb(c.r, c.g, c.b);
            return values;
        }

        private static object? Database()
        {
            try
            {
                return _instance?.Invoke() == null ? null : _animals?.Invoke();
            }
            catch (Exception)
            {
                return null; // not ready yet
            }
        }

        private static Func<object?>? StaticGetter(Type type, string name)
        {
            var property = AccessTools.Property(type, name);
            if (property != null) return () => property.GetValue(null, null);
            var field = AccessTools.Field(type, name);
            return field == null ? (Func<object?>?)null : () => field.GetValue(null);
        }

        private static void Safe(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error("Lighting: " + ex.GetBaseException().Message);
            }
        }
    }
}
