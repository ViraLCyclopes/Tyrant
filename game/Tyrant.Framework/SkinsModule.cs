using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MelonLoader.Utils;
using Tyrant.Framework.Core;
using UnityEngine;

namespace Tyrant.Framework
{
    /// <summary>
    /// Adds the mods' skins to their species once the game's animal database exists: each is a copy of its base skin appended
    /// at its permanent number (skin-slots.json); numbers whose mod is gone get a hidden stand-in (a copy of skin 0). A custom
    /// species' "starting" skin takes no number: it is applied to the species' skin 0, and skins based on 0 wear its PNGs.
    /// </summary>
    internal static class SkinsModule
    {
        private sealed class Added
        {
            public Added(string modId, SkinEntry entry, string directory)
            {
                ModId = modId;
                Entry = entry;
                Directory = directory;
            }

            public string ModId { get; }
            public SkinEntry Entry { get; }
            public string Directory { get; }

            /// <summary>The species' starting skin this skin was copied from (its PNGs go under the skin's own); null for none.</summary>
            public Added? Inherits { get; set; }
        }

        private static readonly MethodInfo CloneMethod = AccessTools.Method(typeof(object), "MemberwiseClone");
        private static readonly Dictionary<object, Added> AddedSkins = new Dictionary<object, Added>(ReferenceComparer.Instance);
        private static readonly HashSet<object> StandIns = new HashSet<object>(ReferenceComparer.Instance);
        /// <summary>Stand-ins of a species whose skin 0 is a starting skin: they look like it (textures, model, sounds), not added.</summary>
        private static readonly Dictionary<object, Added> StandInLooks = new Dictionary<object, Added>(ReferenceComparer.Instance);
        private static readonly Dictionary<object, HashSet<int>> StandInIndices = new Dictionary<object, HashSet<int>>(ReferenceComparer.Instance);
        /// <summary>Species data → skin numbers in Nursery picker order (mod.json "skinOrder"), for species with a starting skin.</summary>
        private static readonly Dictionary<object, int[]> DisplayOrders = new Dictionary<object, int[]>(ReferenceComparer.Instance);
        private static List<LoadedMod> _mods = new List<LoadedMod>();
        private static SkinNumbers _numbers = new SkinNumbers();
        private static bool _canSave = true;
        private static bool _done;
        private static int _waitedFrames;
        private static Type? _persistentData;
        private static Func<object?>? _instance;
        private static Func<object?>? _animals;

        private static string NumbersPath => Path.Combine(MelonEnvironment.UserDataDirectory, "Tyrant", SkinNumbers.FileName);

        /// <summary>
        /// True when any mod adds skins or skin-slots.json numbers any: even with every skin mod gone, saved animals may wear
        /// those numbers and need their stand-ins and the clamp.
        /// </summary>
        public static bool HasSkins => _mods.Count > 0 || _numbers.HasAny;

        /// <summary>True once added skins are set up, or when there are none to add (lighting waits for this).</summary>
        public static bool Done => _done || !HasSkins;

        public static void Prepare(IEnumerable<LoadedMod> mods)
        {
            _mods = mods.Where(m => m.Manifest.Skins.Count > 0).ToList();
            var path = NumbersPath;
            try
            {
                _numbers = SkinNumbers.Parse(File.Exists(path) ? File.ReadAllText(path) : null);
            }
            catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                FrameworkMod.Log.Error($"{SkinNumbers.FileName} could not be read ({ex.Message}); added skins are numbered for this session only and the file is left alone.");
                _numbers = new SkinNumbers();
                _canSave = false;
            }
        }

        /// <summary>Called every frame until the animal database exists (and new species registered); then adds the skins once.</summary>
        public static void Tick()
        {
            if (_done || !HasSkins) return;
            var database = AnimalDatabase();
            if (database == null) return;
            // Skins for new species need them registered first; give up waiting after ~10 s at 60 fps so vanilla skins still come.
            if (!SpeciesModule.RegistrationSettled && ++_waitedFrames < 600) return;
            _done = true;
            try
            {
                Inject(database);
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Error("Added skins could not be set up; only vanilla skins are available: " + ex);
            }
        }

        /// <summary>The display name of the mod that added this skin, or null for a vanilla skin.</summary>
        public static string? ModNameOf(object? skin)
        {
            if (skin == null || !AddedSkins.TryGetValue(skin, out var added)) return null;
            return _mods.FirstOrDefault(m => m.Manifest.Id == added.ModId)?.Manifest.Name ?? added.ModId;
        }

        public static bool IsAdded(object? skin) => skin != null && AddedSkins.ContainsKey(skin);

        public static bool IsStandIn(object? skin) => skin != null && StandIns.Contains(skin);

        public static bool IsStandInIndex(object? speciesData, int index) =>
            speciesData != null && StandInIndices.TryGetValue(speciesData, out var indices) && indices.Contains(index);

        /// <summary>The species' skin numbers in picker order (slot k shows skin [k]); null when it has no saved order.</summary>
        public static int[]? DisplayOrderOf(object? speciesData) =>
            speciesData != null && DisplayOrders.TryGetValue(speciesData, out var order) ? order : null;

        /// <summary>The starting skin an added skin was copied from (skin 0 of a custom species with a starting skin).</summary>
        public static bool TryGetInherited(object? skinData, out string modId, out SkinEntry entry, out string directory)
        {
            if (skinData != null && AddedSkins.TryGetValue(skinData, out var added) && added.Inherits is { } inherits)
            {
                (modId, entry, directory) = (inherits.ModId, inherits.Entry, inherits.Directory);
                return true;
            }
            (modId, entry, directory) = ("", null!, "");
            return false;
        }

        public static bool TryGet(object? skinData, out string modId, out SkinEntry entry, out string directory)
        {
            if (skinData != null && (AddedSkins.TryGetValue(skinData, out var added) || StandInLooks.TryGetValue(skinData, out added)))
            {
                (modId, entry, directory) = (added.ModId, added.Entry, added.Directory);
                return true;
            }
            (modId, entry, directory) = ("", null!, "");
            return false;
        }

        /// <summary>PKPersistentData.Animals once PKPersistentData.Instance exists; members are looked up once, not every frame.</summary>
        private static object? AnimalDatabase()
        {
            if (_persistentData == null)
            {
                _persistentData = AccessTools.TypeByName("PrehistoricKingdom.PKPersistentData");
                _instance = _persistentData == null ? null : StaticGetter(_persistentData, "Instance");
                _animals = _persistentData == null ? null : StaticGetter(_persistentData, "Animals");
                if (_instance == null || _animals == null)
                {
                    FrameworkMod.Log.Error("PKPersistentData.Instance/Animals was not found (game updated?); added skins are off.");
                    _done = true;
                    return null;
                }
            }
            try
            {
                return _instance!() == null ? null : _animals!();
            }
            catch (Exception)
            {
                return null; // not ready yet (its getter throws while the reference is unset)
            }
        }

        private static Func<object?>? StaticGetter(Type type, string name)
        {
            var property = AccessTools.Property(type, name);
            if (property != null) return () => property.GetValue(null, null);
            var field = AccessTools.Field(type, name);
            return field == null ? (Func<object?>?)null : () => field.GetValue(null);
        }

        private static void Inject(object database)
        {
            var numbers = _numbers;
            var get = AccessTools.Method(database.GetType(), "Get", new[] { typeof(string) });
            var messages = new List<string>();
            var changed = false;
            var installed = _mods.SelectMany(m => m.Manifest.Skins.Select(s => (Mod: m, Skin: s)))
                .GroupBy(x => x.Skin.Species, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
            // Species with numbers but no installed skins are set up too: their saved animals need the stand-ins.
            foreach (var species in numbers.SpeciesToSetUp(installed.Keys))
            {
                var group = installed.TryGetValue(species, out var skins) ? skins : new List<(LoadedMod Mod, SkinEntry Skin)>();
                try
                {
                    changed |= SetUp(species, group, get, database, numbers, messages);
                }
                catch (Exception ex)
                {
                    FrameworkMod.Log.Error($"{species}: added skins could not be set up ({ex.GetBaseException().Message}); it keeps the skins added so far.");
                }
            }
            foreach (var message in messages) FrameworkMod.Log.Warning(message);
            if (changed && _canSave)
            {
                try
                {
                    var path = NumbersPath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    AtomicFile.Write(path, numbers.ToJson()); // the permanent numbers: never left half-written by a crash
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    FrameworkMod.Log.Error($"{SkinNumbers.FileName} could not be saved ({ex.Message}); new skins may get other numbers next time.");
                }
            }
        }

        private static bool SetUp(string species, List<(LoadedMod Mod, SkinEntry Skin)> group, MethodInfo? get, object database, SkinNumbers numbers, List<string> messages)
        {
            object? data;
            try
            {
                data = get?.Invoke(database, new object[] { species });
            }
            catch (Exception)
            {
                data = null; // some databases throw on unknown ids instead of returning null
            }
            if (data == null)
            {
                var owner = species.StartsWith("tyrant.", StringComparison.Ordinal) ? species.Split('.') : null;
                foreach (var x in group)
                    FrameworkMod.Log.Warning(owner != null && owner.Length == 3
                        ? $"{x.Skin.Key(x.Mod.Manifest.Id)}: species \"{species}\" is not loaded (mod '{owner[1]}' missing, off, or the species failed); the skin is skipped."
                        : $"{x.Skin.Key(x.Mod.Manifest.Id)}: species \"{species}\" is not in the game; the skin is skipped.");
                return false;
            }
            if (!(Traverse.Create(data).Field("skinsData").GetValue() is IList list) || list.Count == 0) return false;
            var vanilla = list.Count;
            // The starting skin (ModCatalog kept at most one, on its own mod's species) is skin 0 itself: no number.
            var startingSkin = group.Where(x => x.Skin.Starting).Take(1).ToList();
            foreach (var x in startingSkin) ApplyStarting(species, list, x.Mod, x.Skin);
            group = group.Where(x => !x.Skin.Starting).ToList();
            var changed = numbers.Assign(species, vanilla, group.Select(x => x.Skin.Key(x.Mod.Manifest.Id)), messages);
            var byKey = new Dictionary<string, (LoadedMod Mod, SkinEntry Skin)>(StringComparer.Ordinal);
            foreach (var x in group) byKey[x.Skin.Key(x.Mod.Manifest.Id)] = x;
            var standIns = new HashSet<int>();
            int added = 0, reserved = 0, removed = 0;
            foreach (var slot in SkinLayout.For(species, numbers.Of(species), vanilla))
            {
                object? skin = null;
                object? baseSkin = null;
                if (slot.Key != null && byKey.TryGetValue(slot.Key, out var x))
                {
                    try
                    {
                        skin = MakeSkin(list, vanilla, x.Mod, x.Skin, out baseSkin);
                    }
                    catch (Exception ex)
                    {
                        FrameworkMod.Log.Warning($"{slot.Key}: the skin could not be made ({ex.GetBaseException().Message}); it is skipped.");
                        skin = null;
                    }
                    if (skin != null)
                    {
                        AddedSkins[skin] = new Added(x.Mod.Manifest.Id, x.Skin, x.Mod.Directory)
                        {
                            Inherits = baseSkin != null && AddedSkins.TryGetValue(baseSkin, out var starting) ? starting : null,
                        };
                        added++;
                    }
                }
                if (skin == null)
                {
                    skin = Clone(list[0]); // hidden in the Nursery; saved animals wearing this number look like skin 0
                    if (slot.Reserved) reserved++;
                    else
                    {
                        Traverse.Create(skin).Field("skinName").SetValue("(skin from a removed mod)");
                        removed++;
                    }
                    StandIns.Add(skin);
                    if (AddedSkins.TryGetValue(list[0], out var startingLook)) StandInLooks[skin] = startingLook;
                    standIns.Add(slot.Number);
                }
                list.Add(skin); // its index is slot.Number: the layout is contiguous from the vanilla count
            }
            if (standIns.Count > 0) StandInIndices[data] = standIns;
            foreach (var x in startingSkin)
            {
                try { ApplyOrder(species, data, list.Count, x.Mod, x.Skin, numbers); }
                catch (Exception ex)
                {
                    FrameworkMod.Log.Warning($"{species}: the skin picker order could not be applied ({ex.GetBaseException().Message}); the Nursery shows the game's order.");
                }
            }
            FrameworkMod.Log.Msg($"{species}: {added} skin(s) added{(removed > 0 ? $", {removed} kept as stand-ins for removed mods" : "")}{(reserved > 0 ? $", {reserved} reserved position(s) hidden" : "")}.");
            return changed;
        }

        /// <summary>
        /// The species' mod.json "skinOrder" as skin numbers (its starting skin is 0, the others their numbers here); ids that
        /// are gone are dropped and unlisted skins follow (<see cref="SkinPickerOrder.Display"/>). Display only: numbers stay.
        /// </summary>
        private static void ApplyOrder(string species, object data, int count, LoadedMod mod, SkinEntry startingEntry, SkinNumbers numbers)
        {
            if (!mod.Manifest.SkinOrders.TryGetValue(species, out var ids)) return;
            var numbered = numbers.Of(species);
            var wanted = new List<int>();
            foreach (var id in ids)
            {
                if (id == startingEntry.Id) wanted.Add(0);
                else if (numbered.TryGetValue(mod.Manifest.Id + "/" + id, out var number) && number < count) wanted.Add(number);
            }
            DisplayOrders[data] = SkinPickerOrder.Display(count, wanted);
            FrameworkMod.Log.Msg($"{species}: skin picker order applied.");
        }

        /// <summary>
        /// Dresses the species' skin 0 (SpeciesModule's copy of the template skin) as the mod's starting skin: name, colours,
        /// swatch and portraits here; textures, model, rig and sounds follow through AddedSkins.
        /// </summary>
        private static void ApplyStarting(string species, IList list, LoadedMod mod, SkinEntry entry)
        {
            var skin = list[0];
            var key = entry.Key(mod.Manifest.Id);
            try
            {
                SkinColorsModule.Apply(skin, entry, key); // first: the step most likely to fail, before anything else changed
                var thumbnail = Thumbnail(mod, entry);
                if (thumbnail != null) Traverse.Create(skin).Field("skinThumbnail").SetValue(thumbnail);
                if (entry.Portraits is { Count: > 0 }) PortraitModule.Register(skin, mod.Directory, entry.Portraits, inheritFrom: skin); // over the species'
                Traverse.Create(skin).Field("skinName").SetValue(entry.Name);
                AddedSkins[skin] = new Added(mod.Manifest.Id, entry, mod.Directory);
                FrameworkMod.Log.Msg($"{species}: starting skin {key} applied.");
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning($"{key}: the starting skin could not be applied ({ex.GetBaseException().Message}); the species keeps its template skin.");
            }
        }

        private static object? MakeSkin(IList list, int vanilla, LoadedMod mod, SkinEntry entry, out object? baseSkin)
        {
            var key = entry.Key(mod.Manifest.Id);
            baseSkin = null;
            if (int.TryParse(entry.Base, out var index)) baseSkin = index >= 0 && index < vanilla ? list[index] : null;
            else
                for (var i = 0; i < vanilla; i++)
                    if (string.Equals(Traverse.Create(list[i]).Field("skinName").GetValue() as string, entry.Base, StringComparison.OrdinalIgnoreCase))
                    {
                        baseSkin = list[i]; // the first match, as Tyrant picks it
                        break;
                    }
            if (baseSkin == null)
            {
                FrameworkMod.Log.Warning($"{key}: base skin \"{entry.Base}\" is not one of {entry.Species}'s skins; the skin is skipped.");
                return null;
            }
            var skin = Clone(baseSkin);
            Traverse.Create(skin).Field("skinName").SetValue(entry.Name);
            SkinColorsModule.Apply(skin, entry, entry.Key(mod.Manifest.Id)); // its own variation assets when it has "colors"
            var thumbnail = Thumbnail(mod, entry);
            if (thumbnail != null) Traverse.Create(skin).Field("skinThumbnail").SetValue(thumbnail);
            PortraitModule.Register(skin, mod.Directory, entry.Portraits, inheritFrom: baseSkin);
            return skin;
        }

        /// <summary>A copy of a skin; a copy of a skin whose sizes were already multiplied keeps them (<see cref="SizesModule.Cloned"/>).</summary>
        private static object Clone(object skin)
        {
            var clone = CloneMethod.Invoke(skin, null);
            SizesModule.Cloned(skin, clone);
            return clone;
        }

        private static byte[] Rgba(Color32[] pixels)
        {
            var rgba = new byte[pixels.Length * 4];
            for (var k = 0; k < pixels.Length; k++)
            {
                rgba[k * 4] = pixels[k].r;
                rgba[k * 4 + 1] = pixels[k].g;
                rgba[k * 4 + 2] = pixels[k].b;
                rgba[k * 4 + 3] = pixels[k].a;
            }
            return rgba;
        }

        /// <summary>The mod's thumbnail, or a 128 px centre crop of its first diffuse; null keeps the base skin's.</summary>
        private static Sprite? Thumbnail(LoadedMod mod, SkinEntry entry)
        {
            var file = entry.Thumbnail
                       ?? (entry.Male != null && entry.Male.TryGetValue("diffuse", out var male) ? male : null)
                       ?? (entry.Female != null && entry.Female.TryGetValue("diffuse", out var female) ? female : null);
            if (file == null) return null;
            try
            {
                var path = Path.Combine(mod.Directory, file);
                if (!ModPaths.IsInside(path, mod.Directory) || !File.Exists(path)) return null;
                var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!decoded.LoadImage(File.ReadAllBytes(path), false)) return null;
                    const int size = 128;
                    // Read in the texture's own buffer: managed copies of a 4096 px diffuse are two 64 MB arrays per skin, and
                    // the game's managed memory never shrinks again.
                    var data = new NativeBytes(decoded.GetRawTextureData<byte>());
                    byte[] thumb;
                    if (decoded.format == TextureFormat.RGBA32) thumb = Pixels.Thumbnail(data, decoded.width, decoded.height, size, 4, 0, 1, 2, 3);
                    else if (decoded.format == TextureFormat.ARGB32) thumb = Pixels.Thumbnail(data, decoded.width, decoded.height, size, 4, 1, 2, 3, 0);
                    else if (decoded.format == TextureFormat.RGB24) thumb = Pixels.Thumbnail(data, decoded.width, decoded.height, size, 3, 0, 1, 2, -1);
                    else thumb = Pixels.Thumbnail(Rgba(decoded.GetPixels32()), decoded.width, decoded.height, size); // a format LoadImage is not known to give
                    var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = entry.Key(mod.Manifest.Id) + " thumbnail" };
                    texture.LoadRawTextureData(thumb);
                    texture.Apply(false, true);
                    return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                }
                finally
                {
                    UnityEngine.Object.Destroy(decoded);
                }
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning($"{entry.Key(mod.Manifest.Id)}: its thumbnail could not be made ({ex.Message}); the base skin's is shown.");
                return null;
            }
        }
    }
}
