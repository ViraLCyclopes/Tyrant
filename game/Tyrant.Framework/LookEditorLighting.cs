using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;
using static Tyrant.Framework.GameUi;

namespace Tyrant.Framework
{
    /// <summary>
    /// The look editor's Lighting tab (translucency and fur sheen) for a whole skin or species. The first edit gives the scope a
    /// lighting profile of its own (<see cref="LightingModule.Fork"/>); later edits change that profile in place, so dragging a
    /// slider never takes another of the game's 15 slots. Save writes the "lighting" block into the scope's materials.json.
    /// </summary>
    internal static partial class LookEditorWindow
    {
        private const string ThisAnimalOff = "Lighting is set for a whole skin or species. The game has room for only 15 lighting profiles at once, so one per animal would run out.";
        private const string NoLighting = "This game version has no lighting profiles; lighting settings are skipped.";

        private static bool _onLightingTab;
        private static (GameObject Button, Component Label) _lightTab;
        private static LightingDraft? _lightDraft;
        private static LightingValues? _lightStart; // what the scope showed when the draft started: the start of a block with no "from"
        private static ScriptableObject? _lightFork;
        private static string? _likeSpecies; // the species the "Like species" row shows

        private static bool LightingDirty => _lightDraft?.IsDirty == true;

        private static void ChooseLighting()
        {
            _onLightingTab = true;
            _onFurTab = false;
            Rebuild();
        }

        /// <summary>The animal's species data and skin number (null when it cannot be read).</summary>
        private static (object Data, int Skin)? LightingTarget()
        {
            if (_animal == null) return null;
            var data = AccessTools.Property(_animal.GetType(), "BaseData")?.GetValue(_animal, null);
            var skin = AccessTools.Property(_animal.GetType(), "CurrentSkinIDX")?.GetValue(_animal, null) is int i ? i : 0;
            return data == null ? ((object, int)?)null : (data, skin);
        }

        /// <summary>A lighting draft of what is saved for this scope; none for one animal or without a place to save.</summary>
        private static void NewLightingDraft()
        {
            ClearLightingLive();
            _lightDraft = null;
            _lightStart = null;
            if (!LightingModule.Available || _scope == LookScope.Animal || _target?.Owner == null || !(LightingTarget() is { } t)) return;
            var mod = MaterialsModule.Mods.FirstOrDefault(m => m.Manifest.Id == _target.ModId);
            var saved = mod == null ? null : MaterialFolders.LightingOf(mod.Manifest, _target.Owner);
            _lightDraft = new LightingDraft(_scope, saved);
            _lightStart = LightingModule.ValuesOf(t.Data, _scope == LookScope.Species ? -1 : t.Skin);
        }

        /// <summary>The values the draft shows: its start (a preset, a species, none, or what the scope showed) with its values over it.</summary>
        private static LightingValues LightingShown()
        {
            var draft = _lightDraft!.Current;
            var defaults = LightingValues.GameDefaults();
            if (draft.SameAsSpecies)
                return LightingTarget() is { } t ? LightingModule.ValuesOf(t.Data, -1) ?? defaults : defaults;
            var start = draft.From switch
            {
                { None: true } => defaults,
                { Profile: string profile } => LightingModule.PresetValues(profile) ?? _lightStart ?? defaults,
                { Species: string species } => LightingModule.SpeciesValues(species) ?? _lightStart ?? defaults,
                _ => _lightStart ?? defaults,
            };
            return draft.ApplyTo(start);
        }

        private static void LightingRows()
        {
            if (!LightingModule.Available)
            {
                Note(NoLighting);
                return;
            }
            if (_scope == LookScope.Animal)
            {
                Note(ThisAnimalOff);
                return;
            }
            if (_lightDraft == null)
            {
                Note("This look has nowhere to save lighting (see the status line).");
                return;
            }
            var draft = _lightDraft;
            var own = draft.Current;
            var skin = _scope == LookScope.Skin;
            var starts = new List<(string, bool, bool, Action)>
            {
                Option("Game's own", !own.SameAsSpecies && own.From == null, true, () => { draft.SetFrom(null); LightingChanged(rebuild: true); }),
                Option("None", own.From?.None == true, true, () => { draft.SetFrom(new LightingStart { None = true }); LightingChanged(rebuild: true); }),
            };
            if (skin) starts.Add(Option("Same as species", own.SameAsSpecies, true, () => { draft.SetSameAsSpecies(true); LightingChanged(rebuild: true); }));
            Choices("Start from", starts);

            var presets = LightingModule.Presets;
            for (var i = 0; i < presets.Count; i += 4)
                Choices(i == 0 ? "Preset" : "", presets.Skip(i).Take(4).Select(p => Option(p.Name, own.From?.Profile == p.Asset, true, () =>
                {
                    draft.SetFrom(new LightingStart { Profile = p.Asset });
                    LightingChanged(rebuild: true);
                })));
            LikeSpeciesRow(draft);

            var shown = LightingShown();
            foreach (var field in LightingFields.Numbers)
            {
                var key = field.Key;
                SliderRow(field.Label, shown.Get(key), field.Min, field.Max, field.Min, field.Max, true, v => draft.SetValue(key, v));
                Info("light." + key);
            }
            Heading(LightingFields.ColourLabel);
            Info("light.colour");
            ColourRows(new List<Rgb> { shown.TranslucencyColor }, single: true);
            Note(LightingSlots.Line(LightingModule.SlotsInUse));
        }

        /// <summary>‹ species › Use: start from another species' own lighting.</summary>
        private static void LikeSpeciesRow(LightingDraft draft)
        {
            var offered = LightingModule.SpeciesWithLighting();
            if (offered.Count == 0) return;
            var current = draft.Current.From?.Species ?? _likeSpecies;
            var index = Math.Max(0, offered.ToList().FindIndex(id => string.Equals(id, current, StringComparison.OrdinalIgnoreCase)));
            _likeSpecies = offered[index];
            Choices("Like species", new[]
            {
                Option("‹", false, true, () => { _likeSpecies = offered[(index + offered.Count - 1) % offered.Count]; Rebuild(); }),
                Option(_likeSpecies, draft.Current.From?.Species != null, true, () => { draft.SetFrom(new LightingStart { Species = _likeSpecies }); LightingChanged(rebuild: true); }),
                Option("›", false, true, () => { _likeSpecies = offered[(index + 1) % offered.Count]; Rebuild(); }),
            });
        }

        /// <summary>The colour picker's colour on this tab (the draft's, else what it shows).</summary>
        private static List<Rgb>? LightingStops() => _lightDraft == null ? null : new List<Rgb> { LightingShown().TranslucencyColor };

        private static void SetLightingColour(Rgb colour, bool rebuild)
        {
            _lightDraft?.SetColour(colour);
            LightingChanged(rebuild);
        }

        /// <summary>After an edit: the scope's own profile gets the shown values and every animal it reaches is shown again.</summary>
        private static void LightingChanged(bool rebuild)
        {
            // Only a real lighting edit takes a profile of its own (a fork holds one of the game's slots for the whole run).
            if (_lightDraft != null && (_lightDraft.IsDirty || _lightFork != null) && LightingTarget() is { } t)
            {
                if (_lightFork == null)
                {
                    _lightFork = LightingModule.Fork(_scope, t.Data, t.Skin, out var refused);
                    if (_lightFork == null && refused != null) _message = refused;
                }
                if (_lightFork != null)
                {
                    LightingModule.WriteLive(_lightFork, LightingShown());
                    LightingModule.Reapply(LightingAnimals());
                }
            }
            if (rebuild) Rebuild();
            else Footer();
        }

        private static IEnumerable<object> LightingAnimals()
        {
            var animals = new List<object>(_matching);
            if (_animal != null && !animals.Any(a => ReferenceEquals(a, _animal))) animals.Add(_animal); // the Nursery preview is not in the park's lists
            return animals.Where(Alive);
        }

        /// <summary>The scope's lighting back to what is saved (the fork keeps its slot for this run, for the next edit).</summary>
        private static void ClearLightingLive()
        {
            if (_lightFork == null) return;
            _lightFork = null;
            LightingModule.ClearLive();
            LightingModule.Reapply(LightingAnimals());
        }

        private static void ResetLighting()
        {
            if (_lightDraft == null) return;
            _lightDraft.Reset();
            ClearLightingLive();
        }

        /// <summary>Writes the draft's lighting into the scope's materials.json; false (with the message set) when it could not.</summary>
        private static bool SaveLighting()
        {
            if (_lightDraft == null || !_lightDraft.IsDirty || _target?.Owner == null) return true;
            var owner = _target.Owner;
            if (LightingJson.Problem(_lightDraft.Current, "This lighting", owner.Kind != MaterialOwnerKind.Species) is string problem)
            {
                _message = "Not saved: " + problem;
                return false;
            }
            try
            {
                MaterialFolders.SaveOwnerLighting(ModDirectory(create: true)!, owner, _lightDraft.Current);
            }
            catch (Exception ex) when (ex is ManifestException || ex is IOException || ex is UnauthorizedAccessException)
            {
                FrameworkMod.Log.Warning($"The lighting could not be saved: {ex.Message}");
                _message = "Not saved: " + ex.Message;
                return false;
            }
            FilesWritten();
            _lightDraft.MarkSaved();
            _lightFork = null; // LightingModule.Reload (through MaterialsModule.Reload) keeps it as the saved profile
            MaterialsModule.Reload(MaterialsModule.Mods);
            _message = "Lighting saved into " + TargetName() + ".";
            return true;
        }
    }
}
