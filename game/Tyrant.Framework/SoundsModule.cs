using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Tyrant.Framework.Core;

namespace Tyrant.Framework
{
    /// <summary>
    /// Sound replacements in the game: every FMOD event the game creates passes RuntimeManager.CreateInstance(GUID); for one a
    /// mod replaces (for everyone, or for the species/skin of the animal playing it) the game's instance is muted and the mod's
    /// file plays in its place (SoundReplacer). Game and FMOD types are reached by reflection and FMOD's C functions.
    /// </summary>
    internal static class SoundsModule
    {
        private static SoundTable Table = SoundTable.Empty;
        private static SoundReplacer? Replacer;
        private static readonly Random Random = new Random();
        private static readonly Dictionary<IntPtr, string> PathByDescription = new Dictionary<IntPtr, string>();
        private static readonly HashSet<string> Failures = new HashSet<string>();
        private static FieldInfo? InstanceHandle;
        private static PropertyInfo? CoreAnimalProperty;

        /// <summary>The animal whose breathing or skin core is being created (those sounds start outside AnimalAudioEvents).</summary>
        [ThreadStatic] private static object? CoreAnimal;

        public static bool HasSounds => Table.Count > 0;

        public static void Start(IReadOnlyList<LoadedMod> mods, HarmonyLib.Harmony harmony)
        {
            var warnings = new List<string>();
            Table = SoundTable.Build(mods, warnings);
            foreach (var warning in warnings) FrameworkMod.Log.Warning(warning);
            if (Table.Count == 0) return;
            // Every instance is made by FMOD's EventDescription.createInstance(out EventInstance): RuntimeManager.CreateInstance calls it,
            // and the December 2026 game also calls it directly (its animal sounds and AudioManager.CreateInstance no longer go through
            // RuntimeManager). The postfix reads the out value as __0: an object[] __args postfix would zero it (HarmonyX).
            var description = AccessTools.TypeByName("FMOD.Studio.EventDescription");
            var create = description == null ? null : AccessTools.Method(description, "createInstance");
            var postfix = nameof(AfterDescriptionCreateInstance);
            if (create == null || create.GetParameters().Length != 1 || !create.GetParameters()[0].IsOut)
            {
                // An FMOD wrapper without it: the older hook (misses instances the game makes without RuntimeManager).
                var manager = AccessTools.TypeByName("FMODUnity.RuntimeManager");
                var guid = AccessTools.TypeByName("FMOD.GUID");
                create = manager == null || guid == null ? null : AccessTools.Method(manager, "CreateInstance", new[] { guid });
                postfix = nameof(AfterCreateInstance);
            }
            if (create == null)
            {
                FrameworkMod.Log.Warning("Sound replacements are off: FMOD's EventDescription.createInstance was not found (a game update?).");
                Table = SoundTable.Empty;
                return;
            }
            try
            {
                harmony.Patch(create, postfix: new HarmonyMethod(typeof(SoundsModule), postfix));
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning("Sound replacements are off: FMOD's CreateInstance could not be patched (" + ex.Message + "). Other mods still load.");
                Table = SoundTable.Empty;
                return;
            }
            PatchCores(harmony);
            Replacer = new SoundReplacer(new FmodSoundEngine(), message => FrameworkMod.Log.Warning(message));
            var modCount = 0;
            foreach (var mod in mods) if (mod.Manifest.Sounds.Count > 0) modCount++;
            FrameworkMod.Log.Msg($"Replacing {Table.Count} sound(s) ({Table.UniqueCount} unique) from {modCount} mod(s).");
        }

        public static void Tick()
        {
            if (Replacer == null) return;
            try
            {
                Replacer.Tick();
            }
            catch (Exception ex)
            {
                Once("tick", "Sound replacements: " + ex.Message);
            }
        }

        /// <summary>Harmony postfix on EventDescription.createInstance(out EventInstance); __0 is the boxed new FMOD.Studio.EventInstance.</summary>
        private static void AfterDescriptionCreateInstance(object __0) => Created(__0);

        /// <summary>Harmony postfix on RuntimeManager.CreateInstance(GUID) (older FMOD wrappers); __result is the boxed instance.</summary>
        private static void AfterCreateInstance(object __result) => Created(__result);

        private static void Created(object? boxed)
        {
            if (Replacer == null || boxed == null) return;
            PerformanceModule.Enter(CostPart.Sounds);
            try
            {
                InstanceHandle ??= AccessTools.Field(boxed.GetType(), "handle");
                var instance = (IntPtr)(InstanceHandle?.GetValue(boxed) ?? IntPtr.Zero);
                if (instance == IntPtr.Zero) return;
                var path = PathOf(instance);
                if (path == null || !Table.Mentions(path)) return;

                string? species = null, skin = null;
                var maturity = 1f;
                if (Table.NeedsAnimal(path) && (CoreAnimal ?? AnimalOf(path, instance)) is { } animal)
                {
                    species = AnimalInfo.Species(animal);
                    skin = AnimalInfo.SkinKey(animal, species);
                    maturity = AnimalInfo.Maturity(animal);
                }
                var choice = Table.Choose(path, species, skin);
                if (choice == null) return;
                var pitch = species == null ? 1f : AgePitch.For(choice.AgePitch, maturity);
                var music = path.StartsWith("event:/Music", StringComparison.OrdinalIgnoreCase);
                if (Replacer.Start(instance, path, choice, pitch, music, Random) && Failures.Add("first:" + path))
                    FrameworkMod.Log.Msg($"Replaced {path}{(species == null ? "" : $" for {species}")} ({choice.ModId}).");
            }
            catch (Exception ex)
            {
                Once("hook", "Sound replacements: " + ex.Message); // never break the game's audio
            }
            finally { PerformanceModule.Leave(); }
        }

        /// <summary>
        /// AnimalAudioComp creates each animal's breathing and skin core directly: while it does, the animal is known, so a
        /// species' own breathing applies. Optional: without these patches those sounds are only replaced for everyone.
        /// </summary>
        private static void PatchCores(HarmonyLib.Harmony harmony)
        {
            var comp = AccessTools.TypeByName("PrehistoricKingdom.Audio.AnimalAudioComp");
            CoreAnimalProperty = comp == null ? null : AccessTools.Property(comp, "Animal");
            if (comp == null || CoreAnimalProperty == null) return;
            foreach (var name in new[] { "InitializeBreathingCore", "InitializeSkinCore" })
            {
                try
                {
                    var method = AccessTools.Method(comp, name);
                    if (method != null)
                        harmony.Patch(method, prefix: new HarmonyMethod(typeof(SoundsModule), nameof(BeforeCore)),
                            finalizer: new HarmonyMethod(typeof(SoundsModule), nameof(AfterCore)));
                }
                catch (Exception ex)
                {
                    Once("core:" + name, $"Species-only {name.Replace("Initialize", "").ToLowerInvariant()} sounds are off: {ex.Message}");
                }
            }
        }

        private static void BeforeCore(object __instance)
        {
            try
            {
                CoreAnimal = CoreAnimalProperty?.GetValue(__instance, null);
            }
            catch (Exception)
            {
                CoreAnimal = null;
            }
        }

        private static Exception? AfterCore(Exception? __exception)
        {
            CoreAnimal = null;
            return __exception; // the game's own exception, unchanged
        }

        private static string? PathOf(IntPtr instance)
        {
            if (FmodNative.FMOD_Studio_EventInstance_GetDescription(instance, out var description) != FmodNative.Ok) return null;
            if (PathByDescription.TryGetValue(description, out var cached)) return cached;
            var path = FmodNative.ReadPath(description, FmodNative.FMOD_Studio_EventDescription_GetPath);
            if (path != null) PathByDescription[description] = path;
            return path;
        }

        // Game.AudioManager.AnimalAudioEvents (a VList<AnimalAudioEvent>): the entry being started for this path holds the animal.
        private static PropertyInfo? AudioManagerProperty;
        private static FieldInfo? EventsField, ItemsField, AnimalField, DataField, PlayingField, InstField, AudioEventField, InstHandleField;
        private static PropertyInfo? CountProperty;
        private static bool AudioManagerRead;

        private static readonly List<SoundQueueEntry> Queue = new List<SoundQueueEntry>();

        /// <summary>The animal whose queued sound this new instance is (<see cref="SoundOwners.Match"/>); null when none.</summary>
        private static object? AnimalOf(string path, IntPtr instance)
        {
            if (!AudioManagerRead)
            {
                // Once: AccessTools.TypeByName walks every loaded type (about 0.1 s), and this runs for each replaced sound.
                AudioManagerRead = true;
                var game = AccessTools.TypeByName("PrehistoricKingdom.Game") ?? AccessTools.TypeByName("Game");
                AudioManagerProperty = game == null ? null : AccessTools.Property(game, "AudioManager");
            }
            var manager = AudioManagerProperty?.GetValue(null, null);
            if (manager == null) return null;
            EventsField ??= AccessTools.Field(manager.GetType(), "AnimalAudioEvents");
            var list = EventsField?.GetValue(manager);
            if (list == null) return null;
            CountProperty ??= AccessTools.Property(list.GetType(), "Count");
            if (ItemsField == null)
                foreach (var field in AccessTools.GetDeclaredFields(list.GetType()))
                    if (field.FieldType.IsArray) { ItemsField = field; break; }
            if (CountProperty == null || ItemsField == null) return null;
            var count = (int)CountProperty.GetValue(list, null);
            if (!(ItemsField.GetValue(list) is Array items)) return null;
            Queue.Clear();
            var entries = new List<object?>();
            for (var i = 0; i < count && i < items.Length; i++)
            {
                var entry = items.GetValue(i);
                entries.Add(entry);
                if (entry == null)
                {
                    Queue.Add(new SoundQueueEntry(false, IntPtr.Zero, null));
                    continue;
                }
                var type = entry.GetType();
                PlayingField ??= AccessTools.Field(type, "isPlaying");
                InstField ??= AccessTools.Field(type, "eventInst");
                DataField ??= AccessTools.Field(type, "eventData");
                AnimalField ??= AccessTools.Field(type, "animal");
                if (PlayingField == null || InstField == null || DataField == null || AnimalField == null) return null;
                var inst = InstField.GetValue(entry);
                InstHandleField ??= inst == null ? null : AccessTools.Field(inst.GetType(), "handle");
                var handle = inst != null && InstHandleField != null ? (IntPtr)InstHandleField.GetValue(inst) : IntPtr.Zero;
                var data = DataField.GetValue(entry);
                AudioEventField ??= data == null ? null : AccessTools.Field(data.GetType(), "AudioEvent");
                Queue.Add(new SoundQueueEntry(PlayingField.GetValue(entry) is true, handle, data == null ? null : AudioEventField?.GetValue(data) as string));
            }
            var index = SoundOwners.Match(Queue, instance, path);
            return index < 0 ? null : AnimalField!.GetValue(entries[index]);
        }

        private static void Once(string key, string message)
        {
            if (Failures.Add(key)) FrameworkMod.Log.Warning(message);
        }
    }

    /// <summary>An animal's species, skin key and age, read by reflection (as ModelModule does).</summary>
    internal static class AnimalInfo
    {
        // Looked up once per animal type: these run for every replaced sound an animal makes.
        private static readonly Dictionary<(Type, string), PropertyInfo?> Properties = new Dictionary<(Type, string), PropertyInfo?>();

        private static object? Read(object animal, string name)
        {
            var key = (animal.GetType(), name);
            if (!Properties.TryGetValue(key, out var property)) Properties[key] = property = AccessTools.Property(key.Item1, name);
            return property?.GetValue(animal, null);
        }

        public static string? Species(object animal)
        {
            var data = Read(animal, "BaseData");
            return data == null ? null : Traverse.Create(data).Field("speciesID").GetValue() as string;
        }

        /// <summary>"&lt;mod&gt;/&lt;skin&gt;" for a Tyrant skin, else "&lt;species&gt;/&lt;skinName&gt;" for a vanilla one.</summary>
        public static string? SkinKey(object animal, string? species)
        {
            var skinData = Read(animal, "SkinData");
            if (skinData == null) return null;
            if (SkinsModule.TryGet(skinData, out var modId, out var entry, out _)) return entry.Key(modId);
            var name = Traverse.Create(skinData).Field("skinName").GetValue() as string;
            return species == null || string.IsNullOrEmpty(name) ? null : species + "/" + name;
        }

        public static float Maturity(object animal) =>
            Read(animal, "Maturity01") is float maturity ? maturity : 1f;
    }
}
