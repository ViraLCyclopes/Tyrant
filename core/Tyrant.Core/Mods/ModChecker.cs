using System.Globalization;
using StbImageSharp;
using Tyrant.Core.Assets;
using Tyrant.Core.Install;
using Tyrant.Core.Sounds;
using Tyrant.Core.Textures;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Mods;

/// <summary>Errors block an install; warnings are shown but do not.</summary>
public sealed record ModCheckResult(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings)
{
    public bool Ok => Errors.Count == 0;

    /// <summary>Mod-relative colour PNGs without the transparency their vanilla texture cuts feathers or hair out with.</summary>
    public IReadOnlyList<string> MissingCutouts { get; init; } = [];
}

/// <summary>Finds what would go wrong in the game before a mod is installed.</summary>
public sealed class ModChecker(Func<AssetRecord, (int Width, int Height)?> sizeOf, Func<AssetRecord, ImageResult?>? pixelsOf = null, Func<AssetRecord, ImageResult?>? fullPixelsOf = null)
{
    /// <summary>Reads original texture sizes from the game's bundles; a texture that cannot be read just skips the size check.</summary>
    public static ModChecker ForGame(GameInstall install) => new(texture =>
    {
        try
        {
            using var session = new AssetSession(install);
            var facts = TextureFacts.Read(session.Open(texture).BaseField);
            return (facts.Width, facts.Height);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }, Cutouts.GamePixels(install, new BundleAssetReader()), Cutouts.GamePixels(install, new BundleAssetReader(), onlyIfAlpha: false));

    /// <param name="animalMaterialOf">A prefab's animal material (null without a reader); lets Check name-check material settings.</param>
    /// <param name="rigInfo">A species' rig info (its skeleton, bones its animations and growth move); null without the index or dump.</param>
    public ModCheckResult Check(ModProject mod, AssetIndex? index, IReadOnlyList<SpeciesSkins>? species = null, SoundCatalog? sounds = null,
        Func<string, Rigging.RigInfo?>? rigInfo = null, Func<string, SpeciesTemplateStats?>? templateStats = null,
        Func<string, IReadOnlyList<PrefabFieldInfo>?>? prefabFields = null, OtherMods? others = null,
        Func<AssetIndex, AssetRecord, AnimalMaterial?>? animalMaterialOf = null, SizeFacts? sizeFacts = null, bool dumpMayIncludeMods = false,
        LightingCatalogData? lighting = null)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (dumpMayIncludeMods && species is not null)
            warnings.Add("The data dump was made by an older Tyrant, so it may list the skins of mods you had installed as the game's. A skin number only your game has makes the species or skin fail for everyone else. Update Tyrant in game if the app offers it, then Workspace → Run data dump and Check again.");
        foreach (var entry in mod.Manifest.Species)
        {
            if (entry.Icon != null) Image(mod, $"Species {entry.Id} Nursery picture", entry.Icon, errors);
            if (entry.PaleopediaPicture != null) Image(mod, $"Species {entry.Id} Paleopedia picture", entry.PaleopediaPicture, errors);
            if (entry.Swatch != null) Image(mod, $"Species {entry.Id} swatch", entry.Swatch, errors);
            foreach (var (slot, file) in entry.Portraits) Portrait(mod, $"Species {entry.Id} portrait {slot}", file, errors, warnings);
            if (entry.Prefab != null)
            {
                var path = Path.GetFullPath(Path.Combine(mod.Dir, entry.Prefab.Bundle));
                if (!ModPaths.IsInside(path, mod.Dir) || !File.Exists(path))
                    errors.Add($"Species {entry.Id}: prefab bundle is missing: {entry.Prefab.Bundle}");
                else
                {
                    using var input = File.OpenRead(path);
                    var header = new byte[8];
                    if (input.Read(header, 0, header.Length) != 8 || System.Text.Encoding.ASCII.GetString(header) != "UnityFS\0")
                        errors.Add($"Species {entry.Id}: prefab file is not a Unity AssetBundle.");
                }
                warnings.Add($"Species {entry.Id}: custom Unity prefab loading is experimental. Validate with the Unity exporter and test the animal in PK.");
            }
            if (species is null) warnings.Add($"Species {entry.Id}: template not checked because the game data dump is missing.");
            else if (species.FirstOrDefault(s => s.SpeciesId == entry.Base && !s.Vivarium && s.Skins.Count > 0) is not { } template)
                errors.Add($"Species {entry.Id}: '{entry.Base}' is not a regular animal template with skins in the game data dump.");
            else if (template.Skins.All(s => s.Index != entry.StartingSkin))
                errors.Add($"Species {entry.Id}: starts from skin number {entry.StartingSkin} of {entry.Base}, but {entry.Base} only has {string.Join(", ", template.Skins.Select(s => $"{s.Index} {s.Name}"))}, so the game would skip the species. Pick one of those on the species' page.");
            try
            {
                SpeciesStats.RequireCurrent(entry);
                SpeciesDatabase.ValidateEffective(entry.Stats, templateStats?.Invoke(entry.Base)?.Stats ?? new Dictionary<string, double>());
            }
            catch (ManifestException ex) { errors.Add($"Species {entry.Id}: {ex.Message}"); }
        }
        foreach (var (skin, problem) in StartingSkins.Problems(mod.Manifest)) errors.Add($"Skin {skin.Id}: {problem}");
        foreach (var skin in mod.Manifest.Skins.Where(s => s.Starting && s.CopiedFrom is not null && s.Model is null
            && !mod.Manifest.Models.Any(m => m.Target == s.Species && m.HasModelOrRig)))
            warnings.Add($"Skin {skin.Id}: These textures fit {skin.CopiedFrom!.Species}'s model; give this skin that model (Models on its page) or they will not line up.");
        if (mod.Manifest.Species.Count > 0)
        {
            warnings.Add("New species support is experimental; spawning and save/reload need an in-game test. Removing the species mod prevents its saved animals from loading.");
        }
        if (species is not null) species = ModProject.WithSpecies(species, mod.Manifest, others?.Species);
        if (mod.Manifest.Replace.Count == 0 && mod.Manifest.Skins.Count == 0 && mod.Manifest.Models.Count == 0 && mod.Manifest.Sounds.Count == 0
            && mod.Manifest.Species.Count == 0 && mod.Manifest.Assembly is null && mod.PrefabTargets().Count == 0
            && mod.SizeTargets.Count == 0)
            warnings.Add("The mod does nothing yet: add a texture replacement, a skin, a model or a sound.");
        if (index is null && mod.Manifest.Replace.Count > 0)
            warnings.Add("There is no asset index, so the target textures were not checked. Click Index assets on the Workspace tab.");

        foreach (var group in mod.Manifest.Replace.GroupBy(r => r.Texture, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            warnings.Add($"{group.Key} is replaced {group.Count()} times; only the last one is used.");

        foreach (var entry in mod.Manifest.Replace)
        {
            var image = Image(mod, entry.Texture, entry.File, errors);
            if (image is null) continue;
            if (TooLarge(image)) { errors.Add(TooLargeText(entry.Texture, entry.File, image)); continue; }
            if (image.Width % 4 != 0 || image.Height % 4 != 0)
            {
                var (w4, h4) = TextureCooker.CookedSize(image.Width, image.Height);
                warnings.Add($"{entry.Texture}: {entry.File} is {image.Width}x{image.Height}; it will be scaled up to {w4}x{h4} when cooked (compressed textures need sides that are multiples of 4).");
            }

            if (index is not null)
            {
                var target = index.Assets.FirstOrDefault(a => a.Type == "Texture2D" && string.Equals(a.Name, entry.Texture, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    errors.Add($"{entry.Texture} is not in the asset index; check the name (the game would never use this file).");
                    continue;
                }
                var copies = index.Assets.Where(a => a.Type == "Texture2D" && string.Equals(a.Name, entry.Texture, StringComparison.OrdinalIgnoreCase)).ToList();
                if (copies.Count > 1)
                    warnings.Add($"{entry.Texture}: {copies.Count} textures have this name ({string.Join(", ", copies.Select(c => c.DataFile ?? c.Bundle).Distinct(StringComparer.OrdinalIgnoreCase))}); the game replaces all of them.");
                if (sizeOf(target) is { } original && (original.Width, original.Height) != (image.Width, image.Height))
                    warnings.Add($"{entry.Texture}: {entry.File} is {image.Width}x{image.Height} but the original is {original.Width}x{original.Height}; it will look stretched or blurry.");
            }

            if (NormalMap.IsCandidate(entry.Texture) && NormalMaps.Classify(image.Data) == NormalMapKind.Unknown)
                warnings.Add($"{entry.Texture}: {entry.File} does not look like a normal map (neither the blue-purple standard form nor Unity's packed form).");
        }

        if (species is null && mod.Manifest.Skins.Count > 0)
            warnings.Add("There is no data dump, so the skins' species and base skins were not checked (Workspace → Run data dump).");
        foreach (var skin in mod.Manifest.Skins)
        {
            var key = skin.Key(mod.Id);
            VanillaSkin? based = null;
            if (species is not null)
            {
                var target = species.FirstOrDefault(s => string.Equals(s.SpeciesId, skin.Species, StringComparison.OrdinalIgnoreCase));
                if (target is null)
                {
                    var owner = SpeciesUse.ModOf(skin.Species);
                    if (owner is null || owner == mod.Id) errors.Add($"{key}: species \"{skin.Species}\" is not in the game data{(owner is null ? "" : " or this mod")}.");
                    else if (others is not null && others.Mods.ContainsKey(owner)) errors.Add($"{key}: species \"{skin.Species}\" is not in mod '{owner}'.");
                    else warnings.Add($"{key}: skins for {skin.Species} will be skipped in game unless mod '{owner}' is installed.");
                }
                else if (!string.Equals(target.SpeciesId, skin.Species, StringComparison.Ordinal))
                    errors.Add($"{key}: species \"{skin.Species}\" must be written \"{target.SpeciesId}\" (the game matches the exact spelling).");
                else
                {
                    based = int.TryParse(skin.Base, out var number) ? target.Skins.FirstOrDefault(s => s.Index == number)
                        : target.Skins.FirstOrDefault(s => string.Equals(s.Name, skin.Base, StringComparison.OrdinalIgnoreCase));
                    if (based is null) errors.Add($"{key}: base skin \"{skin.Base}\" is not one of {target.SpeciesId}'s skins ({string.Join(", ", target.Skins.Select(s => s.Name))}).");
                }
            }
            if (skin.Thumbnail is not null) Image(mod, $"{key} thumbnail", skin.Thumbnail, errors);
            foreach (var (slot, file) in skin.Portraits ?? new Dictionary<string, string>())
                Portrait(mod, $"{key} portrait {slot}", file, errors, warnings);
            foreach (var (sex, files, baseTextures) in new[] { ("male", skin.Male, based?.Male), ("female", skin.Female, based?.Female) })
            {
                if (files is null) continue;
                foreach (var (slot, file) in files)
                {
                    var image = Image(mod, $"{key} {sex} {slot}", file, errors);
                    if (image is null) continue;
                    if (TooLarge(image)) { errors.Add(TooLargeText($"{key} {sex} {slot}", file, image)); continue; }
                    if (image.Width % 4 != 0 || image.Height % 4 != 0)
                    {
                        var (w4, h4) = TextureCooker.CookedSize(image.Width, image.Height);
                        warnings.Add($"{key} {sex} {slot}: {file} is {image.Width}x{image.Height}; it will be scaled up to {w4}x{h4} when cooked (compressed textures need sides that are multiples of 4).");
                    }
                    if (index is not null && baseTextures is not null && baseTextures.TryGetValue(slot, out var guid)
                        && index.Assets.FirstOrDefault(a => string.Equals(a.Guid, guid, StringComparison.OrdinalIgnoreCase)) is { } original
                        && sizeOf(original) is { } size && (size.Width, size.Height) != (image.Width, image.Height))
                        warnings.Add($"{key} {sex} {slot}: {file} is {image.Width}x{image.Height} but the base texture is {size.Width}x{size.Height}.");
                    if (SkinSlotNames.KindOf(slot) == SlotKind.Normal && NormalMaps.Classify(image.Data) == NormalMapKind.Unknown)
                        warnings.Add($"{key} {sex} {slot}: {file} does not look like a normal map.");
                }
            }
        }
        var textureFiles = new HashSet<string>(ModTextureCooker.TextureFiles(mod.Manifest), StringComparer.OrdinalIgnoreCase);
        foreach (var file in mod.Manifest.Textures.Overrides.Keys.Where(f => !textureFiles.Contains(f)))
            errors.Add($"Texture compression for \"{file}\": not one of the mod's textures (a skin slot or a texture replacement).");
        ColourWarnings(mod, index, species, warnings);
        MaterialProblems(mod, index, species, animalMaterialOf, errors, warnings);
        ModelProblems(mod, species, errors, warnings);
        RigProblems(mod, rigInfo, errors, warnings);
        SoundProblems(mod, species, sounds, others, errors, warnings);
        PrefabProblems(mod, species, prefabFields, errors, warnings);
        SizeProblems(mod, species, sizeFacts, errors, warnings);
        var missing = index is null || pixelsOf is null ? [] : MissingCutouts(mod, index, species, warnings);
        if (lighting is { HasLighting: true }) LightingWarnings(mod, lighting, warnings);
        return new ModCheckResult(errors, warnings) { MissingCutouts = missing };
    }

    /// <summary>Lighting that starts from a preset the game data does not have, and a mod that needs more than the game's 15 slots.</summary>
    private static void LightingWarnings(ModProject mod, LightingCatalogData lighting, List<string> warnings)
    {
        foreach (var (owner, block, _) in ModProject.ResolveLighting(lighting, mod.Manifest))
            if (block.From?.Profile is string name && lighting.Presets.All(p => p.Asset != name))
                warnings.Add($"{owner}: lighting starts from \"{name}\", which the game data does not have.");
        var use = ModProject.SlotUse(lighting, mod.Manifest, []);
        if (use.Game + use.ThisMod > LightingSlots.Usable)
            warnings.Add($"Lighting: this mod needs {use.ThisMod} slot(s); with the game's {use.Game} that is more than the {LightingSlots.Usable} the game has.");
    }

    public const long LargeSoundBytes = 20L * 1024 * 1024;

    /// <summary>
    /// Each sound replacement's files, scope and event (against the dump's sound lists and species when there is a dump). A custom
    /// species ("tyrant.&lt;mod&gt;.&lt;id&gt;", this mod's or another's) plays its template's sounds.
    /// </summary>
    private static void SoundProblems(ModProject mod, IReadOnlyList<SpeciesSkins>? species, SoundCatalog? sounds, OtherMods? others,
        List<string> errors, List<string> warnings)
    {
        string? TemplateOf(string id) => CustomSpeciesTemplate.Of(id, mod.Manifest, others?.Species);
        foreach (var sound in mod.Manifest.Sounds)
        {
            var label = $"Sound {sound.Event} {ModProject.ScopeText(sound.Species, sound.Skin)}";
            if (sound.Species is not null && sound.Skin is not null)
                errors.Add($"{label}: it names both a species and a skin; keep one (a skin already belongs to its species).");
            if (sound.Files.Count == 0) errors.Add($"{label}: it has no files; pick an audio file or remove it.");
            foreach (var file in sound.Files)
            {
                var path = Path.Combine(mod.Dir, file);
                if (!mod.IsInsideMod(file)) { errors.Add($"{label}: {file} is outside the mod folder."); continue; }
                if (!File.Exists(path)) { errors.Add($"{label}: {file} is missing; replace the sound again."); continue; }
                byte[] head;
                using (var stream = File.OpenRead(path))
                {
                    head = new byte[16];
                    head = head[..stream.Read(head, 0, head.Length)];
                }
                if (AudioFormat.Sniff(head) is null) { errors.Add($"{label}: {file} is not an audio file (WAV, OGG, MP3 or FLAC)."); continue; }
                var size = new FileInfo(path).Length;
                if (size > LargeSoundBytes)
                    warnings.Add($"{label}: {file} is {size / (1024 * 1024)} MB; the game loads it into memory, so a shorter or compressed (OGG) file is better.");
            }

            if (sound.Chance == 0)
                warnings.Add($"{label}: its chance is 0, so it never plays; raise the chance or choose Like the game on its page.");
            if (sound.Chance is not null && sounds?.Find(sound.Event) is { OneShot: false })
                warnings.Add($"{label}: it loops, and a chance is only for one-off sounds; it plays while the game's sound does.");
            if (sounds?.Find(sound.Event) is { PerAnimal: false } menuSound && sound.IsUnique)
                warnings.Add($"{label}: {menuSound.Name.ToLowerInvariant()} plays in menus or without an animal, so only a replacement for everyone applies; choose Everyone on its page.");
            if (sounds is not null && sounds.Find(sound.Event) is null)
                warnings.Add(sounds.HasEventList
                    ? $"{label}: {sound.Event} is not one of the game's sounds, so it never plays; copy the name from a species' Sounds list or All sounds."
                    : $"{label}: {sound.Event} is not in the species sound lists. To check every game sound, on the Workspace tab click Run data dump once more.");

            if (sounds?.Find(sound.Event) is { PerAnimal: true } played && sound.Species is { } hearer
                && sounds.SoundsOf(hearer, TemplateOf) is { Sounds.Count: > 0 } plays
                && !plays.Sounds.Any(s => string.Equals(s.Event, sound.Event, StringComparison.OrdinalIgnoreCase)))
                warnings.Add(plays.Template is null
                    ? $"{label}: {plays.SpeciesId} does not play {played.Name.ToLowerInvariant()}, so this replacement is never heard; pick one from its Sounds list."
                    : $"{label}: {hearer} plays {plays.Template}'s sounds and {played.Name.ToLowerInvariant()} is not one of them, so this replacement is never heard; pick one from its Sounds list.");

            if (sound.Species is { } customId && SpeciesUse.ModOf(customId) is { } owner && TemplateOf(customId) is null)
            {
                if (owner == mod.Id) errors.Add($"{label}: species \"{customId}\" is not one of this mod's species.");
                else if (others is not null && others.Mods.ContainsKey(owner)) errors.Add($"{label}: species \"{customId}\" is not in mod '{owner}'.");
                else warnings.Add($"{label}: it plays only when mod '{owner}', which adds {customId}, is installed.");
            }

            if (species is null) continue;
            if (sound.Species is { } speciesId && SpeciesUse.ModOf(speciesId) is null)
            {
                var target = species.FirstOrDefault(s => string.Equals(s.SpeciesId, speciesId, StringComparison.OrdinalIgnoreCase));
                if (target is null) warnings.Add($"{label}: species \"{speciesId}\" is not in the game data, so it never plays.");
                else if (!string.Equals(target.SpeciesId, speciesId, StringComparison.Ordinal))
                    warnings.Add($"{label}: species \"{speciesId}\" must be written \"{target.SpeciesId}\" (the game matches the exact spelling).");
            }
            if (sound.Skin is { } skinKey && UnknownSkin(mod, species, skinKey) is { } problem) warnings.Add($"{label}: {problem}");
        }
    }

    /// <summary>A skin key is "&lt;mod&gt;/&lt;skin id&gt;" (a Tyrant skin) or "&lt;species&gt;/&lt;skin name&gt;" (a game skin); other mods' skins cannot be checked here.</summary>
    private static string? UnknownSkin(ModProject mod, IReadOnlyList<SpeciesSkins> species, string key)
    {
        var slash = key.IndexOf('/');
        if (slash <= 0 || slash == key.Length - 1)
            return $"skin \"{key}\" is not a skin key; pick the skin from the list (it looks like species/skin name or mod/skin).";
        var (owner, name) = (key[..slash], key[(slash + 1)..]);
        if (string.Equals(owner, mod.Id, StringComparison.Ordinal))
            return mod.Manifest.Skins.Any(s => s.Id == name) ? null : $"skin \"{key}\" is not one of this mod's skins.";
        var target = species.FirstOrDefault(s => string.Equals(s.SpeciesId, owner, StringComparison.Ordinal));
        if (target is null) return null;
        return target.Skins.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal))
            ? null
            : $"skin \"{key}\" is not one of {target.SpeciesId}'s skins ({string.Join(", ", target.Skins.Select(s => s.Name))}).";
    }

    /// <summary>Opaque colour PNGs whose vanilla texture is partly see-through; the vanilla one is only decoded for those.</summary>
    /// <summary>Each rig edit (species and skins) against its species' skeleton: unknown bones, bones the game moves, no model of its own.</summary>
    private static void RigProblems(ModProject mod, Func<string, Rigging.RigInfo?>? rigInfo, List<string> errors, List<string> warnings)
    {
        var rigs = mod.Manifest.Models.Where(m => m.Rig is { Count: > 0 })
            .Select(m => (Species: m.Target, Where: $"Rig edit of {m.Target}", Rig: m.Rig!, HasModel: m.File.Length > 0, PerSkin: false))
            .Concat(mod.Manifest.Skins.Where(s => s.Rig is { Count: > 0 })
                .Select(s => (Species: s.Species, Where: $"Skin '{s.Id}'", Rig: s.Rig!, HasModel: s.Model is not null, PerSkin: true)))
            .ToList();
        var notChecked = false;
        foreach (var (speciesId, where, rig, hasModel, perSkin) in rigs)
        {
            if (rigInfo?.Invoke(speciesId) is not { } info)
            {
                notChecked = true;
                if (!hasModel) warnings.Add($"{where}: the rig edit has no model of its own: the game's mesh stretches with the moved bones.");
                continue;
            }
            var (rigErrors, rigWarnings) = Rigging.RigRules.Problems(rig, info, hasModel, where, perSkin);
            errors.AddRange(rigErrors);
            warnings.AddRange(rigWarnings);
        }
        foreach (var entry in mod.Manifest.Models.Where(m => m.HeadRig is not null))
        {
            var own = mod.Manifest.Skins.Where(s => s.Species == entry.Target && (s.Model is not null || s.Rig is { Count: > 0 })).Select(s => s.Id).ToList();
            if (own.Count > 0)
                warnings.Add($"Rig edit of {entry.Target}: it re-aims the species' head look, but skin(s) {string.Join(", ", own)} have their own model or rig edit and keep their own neck, so their heads may not line up when they look around.");
        }
        if (notChecked)
            warnings.Add("Rig edits were not checked against the game's skeleton: on the Workspace tab click Index assets and Run data dump (or 'tyrant assets index' and 'tyrant dump run').");
    }

    /// <summary>Each model's file, species and build report (built by Replace, rebuilt by Check and Install when its .glb changed).</summary>
    private static void ModelProblems(ModProject mod, IReadOnlyList<SpeciesSkins>? species, List<string> errors, List<string> warnings)
    {
        foreach (var (speciesId, file) in mod.AllModelEntries())
        {
            if (!mod.IsInsideMod(file))
            {
                errors.Add($"Model of {speciesId}: {file} points outside the mod; a mod may only use its own files.");
                continue;
            }
            if (species is not null && !species.Any(s => s.SpeciesId == speciesId))
                errors.Add($"Model of {speciesId}: species \"{speciesId}\" is not in the game data.");
            if (!File.Exists(Path.Combine(mod.Dir, file)))
            {
                errors.Add($"Model of {speciesId}: {file} is missing; replace the model again (Mods tab → open the mod → Models, or 'tyrant mod replace-model').");
                continue;
            }
            var report = Tyrant.Core.ModelReplacements.ModelBuilder.ReadReport(mod.Dir, file);
            if (report is null || Tyrant.Core.ModelReplacements.ModelBuilder.IsStale(mod.Dir, file, mod.RigOfFile(file)))
            {
                warnings.Add($"Model of {speciesId}: {file} changed since it was built, or an older Tyrant built it; Check and Install rebuild it.");
                continue;
            }
            errors.AddRange(report.Errors.Select(e => $"Model of {speciesId}: {e}"));
            warnings.AddRange(report.Warnings.Select(w => $"Model of {speciesId}: {w}"));
            if (Tyrant.Core.ModelReplacements.ModelBuilder.OriginChanged(report))
                warnings.Add($"Model of {speciesId}: your file {report.Origin} changed since you added it; to use the new version click Re-import on the model's page (Mods tab → open the mod → Models), or run 'tyrant mod replace-model' again.");
        }
    }

    private static void PrefabProblems(ModProject mod, IReadOnlyList<SpeciesSkins>? species, Func<string, IReadOnlyList<PrefabFieldInfo>?>? prefabFields,
        List<string> errors, List<string> warnings)
    {
        var problems = new List<string>();
        foreach (var (file, overrides) in Tyrant.Framework.Core.PrefabOverrides.ReadFolder(mod.Dir, problems))
        {
            if (species is not null && !species.Any(s => string.Equals(s.SpeciesId, overrides.Target, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"prefabs/{file}: {overrides.Target} is not a species of the game or of this mod; fix the target or remove the file.");
                continue;
            }
            var fields = prefabFields?.Invoke(overrides.Target);
            if (fields is null) continue;
            foreach (var field in overrides.Fields)
            {
                var info = fields.FirstOrDefault(f => f.Object == field.Object && f.Component == field.Component && f.Field == field.Field);
                if (info is null) { warnings.Add($"prefabs/{file}: {overrides.Target}'s prefab has no {field.Label} any more (a game update?); the game skips it."); continue; }
                using var value = System.Text.Json.JsonDocument.Parse(Tyrant.Framework.Core.Json.Write(field.Value));
                if (PrefabFieldTree.CheckValue(info, value.RootElement) is { } problem) warnings.Add($"prefabs/{file}: {problem} The game skips it.");
            }
        }
        errors.AddRange(problems);
    }

    /// <summary>The caution shown for an adult size this far from 1: the size class (agentSize) is never changed, because that needs navmesh data.</summary>
    private const string SizeClassWarning = "the species keeps its size class (paths, enclosure filters); a much bigger or smaller animal may not fit them";

    /// <summary>The caution shown for a species that can grow past the game's own 2× (its automatic size limit lets it).</summary>
    private const string Past2xWarning = "can grow past the game's normal 2× limit; the size class, camera framing, foot placement and enclosure needs were tuned for normal sizes.";

    /// <summary>
    /// Sizes: each sizes/ file's target and values, whether the species stays within Tyrant's own bounds of 0.01 to 100 (with the
    /// random hatching range and its own genetic ranges; within them its size limit follows), whether it passes the game's 2×,
    /// an old file's ignored "limit", and old record edits of the growth curve.
    /// </summary>
    private static void SizeProblems(ModProject mod, IReadOnlyList<SpeciesSkins>? species, SizeFacts? facts, List<string> errors, List<string> warnings)
    {
        var problems = new List<string>();
        var sized = SizeSettings.ReadFolder(mod.Dir, problems);
        errors.AddRange(problems);
        var text = (double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        foreach (var (file, sizes) in sized)
        {
            if (species is not null && !species.Any(s => string.Equals(s.SpeciesId, sizes.Target, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"sizes/{file}: {sizes.Target} is not a species of the game or of this mod; fix the target or remove the file.");
                continue;
            }
            if (sizes.Limit is not null)
                warnings.Add($"sizes/{file}: The size limit is automatic now; this file's limit is ignored and is removed the next time you save.");
            if (sizes.Adult is double adult && (adult >= 1.5 || adult <= 0.65))
                warnings.Add($"sizes/{file}: {sizes.Target}'s adult size {text(adult)} is far from the original: {SizeClassWarning}.");
            if (facts?.Original(sizes.Target) is not { } original) continue;
            if (SpeciesSizes.Extremes(original, sizes, facts) is not { } extremes) continue;
            if (SpeciesSizes.PastBoundsProblem(original, sizes, facts) is { } past)
                errors.Add($"sizes/{file}: {past}");
            else if (extremes.Max > SizeMath.FinalMax)
                warnings.Add($"sizes/{file}: {sizes.Target} {Past2xWarning}");
        }
        foreach (var entry in mod.Manifest.Species)
        {
            var edited = SpeciesSizes.RecordEdits(entry);
            if (edited.Count > 0)
                warnings.Add($"Species {entry.Id}: its record edits {string.Join(", ", edited)} change its size outside Size. Set sizes in Size instead, and clear "
                    + $"these in the app with Remove old size edits on its Size card ('tyrant mod size {mod.Id} {entry.Key(mod.Id)} --remove-record-edits').");
        }
    }

    private List<string> MissingCutouts(ModProject mod, AssetIndex index, IReadOnlyList<SpeciesSkins>? species, List<string> warnings)
    {
        var missing = new List<string>();
        var vanillaShare = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, vanillas) in Cutouts.ByFile(mod, index, species))
        {
            var path = Path.GetFullPath(Path.Combine(mod.Dir, file));
            if (!ModPaths.IsInside(path, mod.Dir) || !File.Exists(path)) continue;
            double share;
            try
            {
                using var stream = File.OpenRead(path);
                share = Cutouts.SeeThrough(ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha).Data);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or ArgumentException)
            {
                continue; // already reported as unreadable
            }
            if (share >= Cutouts.Lost) continue;
            AssetRecord? vanilla = null;
            var original = 0.0;
            foreach (var candidate in vanillas) // the one with the most cutouts decides
            {
                var key = candidate.Guid ?? $"{candidate.Bundle}#{candidate.PathId}";
                if (!vanillaShare.TryGetValue(key, out var candidateShare))
                    vanillaShare[key] = candidateShare = pixelsOf!(candidate) is { } pixels ? Cutouts.SeeThrough(pixels.Data) : 0;
                if (candidateShare > original) (vanilla, original) = (candidate, candidateShare);
            }
            if (vanilla is null || original < Cutouts.UsesCutouts) continue;
            missing.Add(file);
            warnings.Add($"{file} has no see-through pixels, but {vanilla.Name} cuts feathers or hair out with them ({original:P0} of it is see-through): " +
                         "in game those parts would show as solid shapes. Keep the alpha channel when saving, or use Restore cutouts.");
        }
        return missing;
    }

    private static void Portrait(ModProject mod, string label, string file, List<string> errors, List<string> warnings)
    {
        if (Image(mod, label, file, errors) is { } image && !PortraitSlots.IsTwoToOne(image.Width, image.Height))
            warnings.Add($"{label}: {file} is {image.Width}x{image.Height}; the game shows portraits at 2:1 (128x64), so it will look stretched.");
    }

    private static bool TooLarge(ImageResult image) => image.Width > TexturePack.MaxSide || image.Height > TexturePack.MaxSide;

    private static string TooLargeText(string label, string file, ImageResult image) =>
        $"{label}: {file} is {image.Width}x{image.Height}; textures can be at most {TexturePack.MaxSide} pixels on a side (the game could not load a bigger cooked texture).";

    /// <summary>Checks one PNG of the mod; returns the decoded image, or null after adding an error.</summary>
    private static ImageResult? Image(ModProject mod, string label, string file, List<string> errors)
    {
        var path = Path.GetFullPath(Path.Combine(mod.Dir, file));
        if (!ModPaths.IsInside(path, mod.Dir)) { errors.Add($"{label}: \"{file}\" points outside the mod folder."); return null; }
        if (!File.Exists(path)) { errors.Add($"{label}: {file} is missing."); return null; }
        try
        {
            if (!HasPngSignature(path)) { errors.Add($"{label}: {file} is not a PNG (other image formats are not supported in game)."); return null; }
            using var stream = File.OpenRead(path);
            return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"{label}: {file} could not be read ({ex.Message}); is it open in another program?");
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            errors.Add($"{label}: {file} is not a readable PNG.");
            return null;
        }
    }

    private const int RampSamples = 32;

    /// <summary>
    /// Each skin's, species' and vanilla skin's material settings: ramp and mask files, material names that are not the animal's (only with the asset index and a way to read the prefab's materials),
    /// iridescence turned off everywhere, and vanilla skins the game data does not have.
    /// </summary>
    private static void MaterialProblems(ModProject mod, AssetIndex? index, IReadOnlyList<SpeciesSkins>? species,
        Func<AssetIndex, AssetRecord, AnimalMaterial?>? animalMaterialOf, List<string> errors, List<string> warnings)
    {
        static string SpeciesOf(string vanillaKey) => vanillaKey[..Math.Max(0, vanillaKey.IndexOf('/'))];
        var owners = mod.Manifest.Skins.Where(s => s.Materials is not null)
            .Select(s => (Key: s.Key(mod.Id), s.Species, Skin: (SkinEntry?)s, Materials: s.Materials!))
            .Concat(mod.Manifest.SpeciesMaterials.Select(m => (Key: m.Key, Species: m.Key, Skin: (SkinEntry?)null, Materials: m.Value)))
            .Concat(mod.Manifest.VanillaSkinMaterials.Select(m => (Key: m.Key, Species: SpeciesOf(m.Key), Skin: (SkinEntry?)null, Materials: m.Value)));
        if (species is not null)
            foreach (var key in mod.Manifest.VanillaSkinMaterials.Keys)
            {
                var skinName = key[(key.IndexOf('/') + 1)..];
                var known = species.FirstOrDefault(s => string.Equals(s.SpeciesId, SpeciesOf(key), StringComparison.OrdinalIgnoreCase))?.Skins
                    .Any(v => string.Equals(v.Name, skinName, StringComparison.OrdinalIgnoreCase)) == true;
                if (!known) warnings.Add($"Vanilla skin \"{key}\" is not in the game data; it applies to no animal.");
            }
        var animals = new Dictionary<string, AnimalMaterial?>(StringComparer.OrdinalIgnoreCase);
        AnimalMaterial? MaterialOf(string speciesId)
        {
            if (index is null || animalMaterialOf is null) return null;
            if (animals.TryGetValue(speciesId, out var known)) return known;
            var guid = species?.FirstOrDefault(s => string.Equals(s.SpeciesId, speciesId, StringComparison.OrdinalIgnoreCase))?.PrefabGuid;
            var prefab = guid is null ? null : index.Assets.FirstOrDefault(a => a.Type == "GameObject" && string.Equals(a.Guid, guid, StringComparison.OrdinalIgnoreCase));
            return animals[speciesId] = prefab is null ? null : animalMaterialOf(index, prefab);
        }
        foreach (var (key, speciesId, skin, materials) in owners)
        {
            var animal = MaterialOf(speciesId);
            foreach (var (name, material) in materials)
            {
                var isAnimals = animal is null || string.Equals(name, animal.Name, StringComparison.Ordinal);
                if (!isAnimals) errors.Add($"{key}: {MaterialMessages.NotAnimalMaterial(name, animal!.Name)}");
                if (material.Fur?.Mask?.File is { } furMask) Image(mod, $"{key} fur mask", furMask, errors);
                if (material.Fur?.InfantMask?.File is { } infantMask) Image(mod, $"{key} baby fur mask", infantMask, errors);
                if (material.Iridescence is not { } iridescence) continue;
                if (iridescence.Ramp?.File is { } ramp && Image(mod, $"{key} iridescence ramp", ramp, errors) is { } rampImage && rampImage.Width < RampSamples)
                    warnings.Add($"{key} iridescence ramp: {ramp} is {rampImage.Width} px wide; the game samples {RampSamples} or more.");
                if (iridescence.Mask?.File is { } mask) Image(mod, $"{key} iridescence mask", mask, errors);
                SpeciesReference($"{key} iridescence ramp", iridescence.Ramp?.Species, "ramp", m => m.Ramp, species, MaterialOf, errors, warnings);
                SpeciesReference($"{key} iridescence mask", iridescence.Mask?.Species, "mask", m => m.Mask, species, MaterialOf, errors, warnings);
                // A mask "from" a slot the mod skin has no PNG for is fine: the framework takes the game's map, as for vanilla skins.
                // A baby strength above 0 shimmers on the young (fading as they grow): that is not off.
                if (isAnimals && animal is not null && animal.Ramp is null && iridescence.Strength is { } strength && !(iridescence.BabyStrength > 0)
                    && strength.Normal == 0 && (strength.Albino ?? 0) == 0 && (strength.Melanistic ?? 0) == 0 && (strength.Leucistic ?? 0) == 0)
                    warnings.Add($"{key}: iridescence strength is 0 everywhere, so it is off.");
            }
        }
    }

    /// <summary>
    /// A ramp or mask taken from a species (<c>{ "species": id }</c>): the id must be a vanilla species of the dump, written as
    /// the game writes it, whose material has that texture (checked when its material can be read).
    /// </summary>
    private static void SpeciesReference(string label, string? id, string part, Func<AnimalMaterial, AssetRecord?> texture, IReadOnlyList<SpeciesSkins>? species,
        Func<string, AnimalMaterial?> materialOf, List<string> errors, List<string> warnings)
    {
        if (id is null) return;
        if (species is null)
        {
            warnings.Add($"{label}: species \"{id}\" was not checked (there is no data dump).");
            return;
        }
        var target = species.FirstOrDefault(s => string.Equals(s.SpeciesId, id, StringComparison.OrdinalIgnoreCase) && SpeciesUse.ModOf(s.SpeciesId) is null);
        if (target is null) errors.Add($"{label}: species \"{id}\" is not in the game data.");
        else if (!string.Equals(target.SpeciesId, id, StringComparison.Ordinal)) errors.Add($"{label}: species \"{id}\" must be written \"{target.SpeciesId}\" (the game matches the exact spelling).");
        else if (materialOf(target.SpeciesId) is { } material && texture(material) is null)
            errors.Add($"{label}: {target.SpeciesId}'s material has no iridescence {part} to take.");
    }

    /// <summary>Pattern colours that could never show (no red in the pattern map); extra maps that the game would colour as eyes (red above 0.9).</summary>
    private void ColourWarnings(ModProject mod, AssetIndex? index, IReadOnlyList<SpeciesSkins>? species, List<string> warnings)
    {
        foreach (var skin in mod.Manifest.Skins)
        {
            var key = skin.Key(mod.Id);
            var based = species is null ? null : BaseSkin(species, skin);
            foreach (var (sex, ownFiles, textures) in new[] { ("male", skin.Male, based?.Male), ("female", skin.Female, based?.Female) })
            {
                // A sex without its own files still wears the skin (the base skin's textures) and gets its pattern colours.
                var files = ownFiles ?? new Dictionary<string, string>();
                foreach (var (patternSlot, extraSlot) in new[] { ("pattern", "extra"), ("infantPattern", "infantExtra") })
                {
                    if (skin.Colors?.Pattern is not null)
                    {
                        var pattern = files.TryGetValue(patternSlot, out var patternFile) ? Decode(mod, patternFile) : Vanilla(index, textures, patternSlot);
                        if (pattern is not null && Share(pattern, p => p.R > 10) < 0.001)
                            warnings.Add($"{key} {sex}: colors.pattern is set, but the {patternSlot} map has no red anywhere, so the pattern colours would never show there. Paint red where they should go.");
                    }
                    if (files.TryGetValue(extraSlot, out var extraFile) && Decode(mod, extraFile) is { } extra && Vanilla(index, textures, extraSlot) is { } original)
                    {
                        var wrong = 0;
                        for (var y = 0; y < extra.Height; y++)
                        for (var x = 0; x < extra.Width; x++)
                        {
                            var o = original.Data[((y * original.Height / extra.Height) * original.Width + x * original.Width / extra.Width) * 4];
                            if (extra.Data[(y * extra.Width + x) * 4] > 230 && o <= 230) wrong++;
                        }
                        var share = (double)wrong / (extra.Width * extra.Height);
                        if (share > 0.005)
                            warnings.Add($"{key} {sex}: {extraFile} is brighter than 90% red outside the base skin's eyes ({share:P1} of it): the game colours those parts as eyes. Keep skin below 230 in the red channel.");
                    }
                }
            }
        }
    }

    private static VanillaSkin? BaseSkin(IReadOnlyList<SpeciesSkins> species, SkinEntry skin)
    {
        var target = species.FirstOrDefault(s => string.Equals(s.SpeciesId, skin.Species, StringComparison.OrdinalIgnoreCase));
        if (target is null) return null;
        return int.TryParse(skin.Base, out var number) ? target.Skins.FirstOrDefault(s => s.Index == number)
            : target.Skins.FirstOrDefault(s => string.Equals(s.Name, skin.Base, StringComparison.OrdinalIgnoreCase));
    }

    private ImageResult? Vanilla(AssetIndex? index, IReadOnlyDictionary<string, string>? textures, string slot) =>
        index is null || fullPixelsOf is null || textures is null || !textures.TryGetValue(slot, out var guid)
            || index.Assets.FirstOrDefault(a => string.Equals(a.Guid, guid, StringComparison.OrdinalIgnoreCase)) is not { } asset
            ? null
            : fullPixelsOf(asset);

    private static ImageResult? Decode(ModProject mod, string file)
    {
        var path = Path.GetFullPath(Path.Combine(mod.Dir, file));
        if (!ModPaths.IsInside(path, mod.Dir) || !File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or ArgumentException)
        {
            return null; // reported as unreadable elsewhere
        }
    }

    private static double Share(ImageResult image, Func<(byte R, byte G, byte B), bool> test)
    {
        var hits = 0;
        for (var i = 0; i < image.Data.Length; i += 4)
            if (test((image.Data[i], image.Data[i + 1], image.Data[i + 2]))) hits++;
        return (double)hits / (image.Width * image.Height);
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    internal static bool HasPngSignature(string path)
    {
        using var stream = File.OpenRead(path);
        var head = new byte[PngSignature.Length];
        return stream.Read(head, 0, head.Length) == head.Length && head.AsSpan().SequenceEqual(PngSignature);
    }
}
