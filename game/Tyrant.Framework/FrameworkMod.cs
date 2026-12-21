using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MelonLoader;
using MelonLoader.Utils;
using Tyrant.Framework;
using Tyrant.Framework.Core;

[assembly: MelonInfo(typeof(FrameworkMod), "Tyrant Framework", FrameworkInfo.Version, "Tyrant")]
[assembly: MelonGame("Blue Meridian", "Prehistoric Kingdom")]

namespace Tyrant.Framework
{
    /// <summary>Loads the mods in UserData/Tyrant/Mods and applies them in memory; it never changes a game file.</summary>
    public sealed class FrameworkMod : MelonMod
    {
        internal static MelonLogger.Instance Log = null!;
        internal static ReplacementTable Replacements = ReplacementTable.Empty;
        internal static readonly List<TyrantMod> CodeMods = new List<TyrantMod>();

        /// <summary>UserData/Tyrant: mods.json, the Mods folder, the per-park looks.</summary>
        internal static string TyrantDirectory => Path.Combine(MelonEnvironment.UserDataDirectory, "Tyrant");

        internal static string ModsDirectory => Path.Combine(TyrantDirectory, "Mods");

        /// <summary>This game start is a data dump: nothing was loaded or patched, and nothing may run.</summary>
        private bool _dumping;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            try
            {
                if (DumpMarker.IsActive(TyrantDirectory, DateTime.UtcNow))
                {
                    _dumping = true;
                    Log.Msg("Tyrant is running a data dump: no mods are applied this time, so it lists only the game's own content.");
                    return;
                }
                Load();
            }
            catch (Exception ex)
            {
                Log.Error("The Tyrant framework could not start; no mods are applied: " + ex);
            }
        }

        public override void OnLateInitializeMelon()
        {
            foreach (var mod in CodeMods) Safe(mod, m => m.OnGameLoaded(), nameof(TyrantMod.OnGameLoaded));
        }

        public override void OnUpdate()
        {
            if (_dumping) return;
            PerformanceModule.Tick(); // first: the frame that just ended
            PerformanceModule.Enter(CostPart.Update);
            try
            {
                TickModules();
            }
            finally
            {
                PerformanceModule.Leave();
            }
        }

        private static void TickModules()
        {
            SpeciesModule.Tick();
            SkinsModule.Tick(); // adds skins once the animal database exists, before a park loads
            LightingModule.Tick(); // then lighting profiles, once species and skins exist
            MaterialTextureModule.Tick();
            SoundsModule.Tick();
            LookEditorModule.Tick(); // the in-game look editor: its button, window and the park's per-animal looks
            MaterialsModule.Tick(); // frees the textures of edits that were replaced
            ModelModule.Tick(); // release unused custom models after previews and skin changes
            TextureCache.Tick(); // frees mod textures no animal wears any more
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (!_dumping) MaterialTextureModule.OnSceneLoaded();
        }

        public override void OnDeinitializeMelon() => SpeciesModule.ReleaseTemplateAssets();

        internal static void Safe(TyrantMod mod, Action<TyrantMod> call, string what)
        {
            try
            {
                call(mod);
            }
            catch (Exception ex)
            {
                Log.Error($"{mod.ModId}: {what} failed: {ex}");
            }
        }

        private void Load()
        {
            var root = TyrantDirectory;
            var sources = ModCatalog.Discover(ModsDirectory); // an unreadable mod is skipped, not fatal
            var plan = ModCatalog.Plan(sources, ReadList(Path.Combine(root, ModList.FileName)), FrameworkInfo.Version);

            foreach (var warning in plan.Warnings) Log.Warning(warning);
            foreach (var skipped in plan.Skipped) Log.Warning($"{skipped.Id}: skipped — {skipped.Reason}");
            Replacements = ReplacementTable.Build(plan.Mods, out var messages);
            foreach (var message in messages) Log.Warning(message);
            TexturePacks.Start(plan.Mods);
            MaterialTextureModule.Start(); // replacements on objects other than animals
            foreach (var mod in plan.Mods)
            {
                Log.Msg($"{mod.Manifest.Id} {mod.Manifest.Version}: {mod.Manifest.Species.Count} species, {mod.Manifest.Replace.Count} texture replacement(s), {mod.Manifest.Skins.Count} skin(s), {mod.Manifest.Models.Count} model(s), {mod.Manifest.Sounds.Count} sound(s){(mod.Manifest.Assembly == null ? "" : ", code")}");
                if (mod.Manifest.Assembly != null) CodeModLoader.Load(mod, CodeMods); // logs and skips a broken code mod
            }
            PerformanceModule.Start(); // off unless the player switched it on
            SpeciesModule.Start(plan.Mods, HarmonyInstance);
            PrefabModule.Start(plan.Mods);
            SpawnHook.Start(HarmonyInstance);
            SkinsModule.Prepare(plan.Mods);
            PortraitModule.Start(plan.Mods, HarmonyInstance);
            ModelModule.Start(plan.Mods);
            if (ModelModule.HasModels) RigModule.Start(HarmonyInstance);
            HeadRigModule.Start(plan.Mods, HarmonyInstance);
            SizesModule.Start(plan.Mods, HarmonyInstance); // species sizes and size ranges (size limits follow them); nothing is patched without them
            MaterialsModule.Start(plan.Mods);
            MaterialsModule.Patch(HarmonyInstance); // always: the in-game editor works on animals no mod covers
            LightingModule.Start(MaterialsModule.Mods); // MaterialsModule.Mods includes Vanilla Looks
            LookEditorModule.Patch(HarmonyInstance); // the placement hook for looks bound to an incubating animal
            LookEditorModule.Start();
            SoundsModule.Start(plan.Mods, HarmonyInstance);
            if (Replacements.Count > 0 || CodeMods.Count > 0 || SkinsModule.HasSkins || ModelModule.HasModels) AnimalTexturePatch.Apply(HarmonyInstance);
            if (SkinsModule.HasSkins) SkinPatches.Apply(HarmonyInstance);
            Log.Msg($"Tyrant framework {FrameworkInfo.Version}: {plan.Mods.Count} mod(s) loaded, {plan.Skipped.Count} skipped.");
        }

        /// <summary>mods.json text, or null when it is missing or unreadable (then every mod loads, sorted by id).</summary>
        private static string? ReadList(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Warning($"UserData/Tyrant/{ModList.FileName} could not be read ({ex.Message}); every installed mod is loaded, sorted by id.");
                return null;
            }
        }
    }
}
