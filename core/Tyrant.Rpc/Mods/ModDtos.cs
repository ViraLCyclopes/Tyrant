namespace Tyrant.Rpc.Mods;

/// <summary>
/// A mod in the workspace or the game. State: notInstalled, installed, changed (edited since install) or gameOnly
/// (installed, but not in this workspace). Enabled is null when the mod is not installed.
/// </summary>
/// <summary>
/// Clashes: species whose model or rig edit a later enabled mod in the load order overrides (the game uses the later one).
/// UsesSpeciesFrom: the other mods whose custom species its skins are for (as <see cref="ModDetail.UsesSpeciesFrom"/>); null for none.
/// GameLooks: the in-game editor changed material folders of the installed copy that install or remove would throw away
/// (mods.looksChanges lists them); for a mod only in the game, that it has material folders at all.
/// </summary>
public sealed record ModRow(string Id, string Name, string Version, string? Author, int Replacements, int Skins, string State, bool? Enabled, string? Dir, string? Error,
    IReadOnlyList<string>? Clashes = null, IReadOnlyList<ModSpeciesUseDto>? UsesSpeciesFrom = null, string? Cooked = null, bool GameLooks = false);

public sealed record ModsListResult(IReadOnlyList<ModRow> Mods, bool FrameworkInstalled, bool FrameworkOutdated = false);

/// <summary>Out: where to write the zip; null writes &lt;workspace&gt;/exports/&lt;id&gt;-&lt;version&gt;.zip.</summary>
/// <summary>IncludePngs: also put the PNGs textures.tpack holds in the zip (bigger; others can edit them without quality loss).</summary>
public sealed record ModExportParams(string Id, string? Out = null, bool IncludePngs = false);

public sealed record ModExportResult(string Path, IReadOnlyList<string> Warnings);

public sealed record ModImportParams(string File, bool Replace = false);

/// <summary>The imported mod's id, its Check errors and warnings, and the refreshed list.</summary>
/// <summary>Extracted: how many PNGs came from the mod's cooked pack (a zip or game copy without its PNGs).</summary>
public sealed record ModImportResult(string Id, IReadOnlyList<string> Problems, ModsListResult Mods, int Extracted = 0);

/// <summary>A mod only in the game folder (UserData/Tyrant/Mods/&lt;id&gt;), copied into the workspace.</summary>
public sealed record ModCopyFromGameParams(string Id, bool Replace = false);

/// <summary>
/// A material folder (materials/&lt;skins, species or vanilla-skins&gt;/&lt;folder&gt;) not as installed: GameChanged when the
/// in-game editor changed it in the installed copy, ProjectChanged when the workspace did (both: the user picks a side).
/// </summary>
public sealed record ModLooksChangeDto(string Folder, bool GameChanged, bool ProjectChanged);

public sealed record ModLooksChanges(IReadOnlyList<ModLooksChangeDto> Changes);

/// <summary>Folders: the material folders (as mods.looksChanges names them) whose game copy replaces the workspace's.</summary>
public sealed record ModBringInLooksParams(string Id, IReadOnlyList<string> Folders);

/// <summary>Pack: a textures.tpack; Out: the folder its PNGs go to (at their paths in the mod).</summary>
public sealed record TexturesExtractParams(string Pack, string Out);

/// <summary>Skipped: entries whose path points outside the folder, or that could not be decoded.</summary>
public sealed record TexturesExtractResult(int Written, IReadOnlyList<string> Skipped, string Out);

public sealed record ModCreateParams(string Id, string? Name = null, string? Author = null);

/// <summary>Texture: name, Addressables path, GUID or ref. Png: null uses the texture's exported PNG.</summary>
public sealed record ModReplaceParams(string Id, string Texture, string? Png = null);

public sealed record ModIdParams(string Id);

public sealed record ModIdsParams(IReadOnlyList<string> Ids);

public sealed record ModEnableParams(string Id, bool Enabled);

/// <summary>MissingCutouts: colour PNGs that lost the see-through parts (feathers, hair) of their vanilla texture.</summary>
public sealed record ModCheckReport(IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, IReadOnlyList<string>? MissingCutouts = null);

public sealed record ModRestoreCutoutsResult(IReadOnlyList<string> Restored, IReadOnlyList<string> Problems);

public sealed record ModInstallResult(string Message, IReadOnlyList<string> Warnings);

public sealed record VanillaSkinRow(int Index, string Name, bool Male, bool Female);

/// <summary>PrefabGuid: the species prefab's Addressables GUID (the Assets tab finds a prefab's species by it).</summary>
public sealed record SpeciesSkinsRow(string SpeciesId, bool Vivarium, IReadOnlyList<VanillaSkinRow> Skins, string? PrefabGuid = null);

/// <summary>Species and their vanilla skins from the data dump; HasDump false when there is none yet.</summary>
public sealed record ModSpeciesResult(bool HasDump, IReadOnlyList<SpeciesSkinsRow> Species);

public sealed record ModAddSkinParams(string Id, string Species, string Name, string? Base = null, bool Male = true, bool Female = true, bool Maps = false,
    string? Group = null);

public sealed record OrphanSkinRow(string Species, string Key, int Number);

public sealed record SkinSlotsResult(IReadOnlyList<OrphanSkinRow> Orphans);

public sealed record ModForgetSkinsParams(IReadOnlyList<string> Keys);

/// <summary>One added skin as the mod editor shows it. BaseMaleSlots / BaseFemaleSlots: the base skin's slots (null without a data dump).</summary>
public sealed record ModSkinDto(string Id, string Key, string Species, string Name, string Base, string? Thumbnail,
    IReadOnlyDictionary<string, string>? Male, IReadOnlyDictionary<string, string>? Female, string? ColorsJson,
    IReadOnlyList<string>? BaseMaleSlots, IReadOnlyList<string>? BaseFemaleSlots, string? Model = null, IReadOnlyList<ModRigBone>? Rig = null,
    string? Group = null, IReadOnlyDictionary<string, string>? Portraits = null, bool Starting = false, string? CopiedFromSpecies = null, int? CopiedFromSkin = null,
    string? MaterialsJson = null, string? LightingJson = null);

/// <summary>One portrait to set: a PNG file path, or base64 PNG data (Rendered: made by the app from the 3D view). Null resets the slot.</summary>
public sealed record ModPortraitSourceDto(string? Png = null, string? Data = null, bool Rendered = false);
public sealed record ModSetPortraitsParams(string Id, string Revision, string Skin, IReadOnlyDictionary<string, ModPortraitSourceDto?> Set);
public sealed record ModSetSpeciesPortraitsParams(string Id, string Revision, string SpeciesId, IReadOnlyDictionary<string, ModPortraitSourceDto?> Set);
public sealed record ModPortraitsParams(string Id, string? Skin = null, string? SpeciesId = null);
/// <summary>What a portrait slot shows: File is a path in the preview cache the app may load (null when nothing); Width/Height 0 when unknown.</summary>
public sealed record ModPortraitDto(string Slot, string? File, bool Own, bool Rendered, int Width, int Height, bool Inherited = false);
public sealed record ModPortraitsResult(IReadOnlyList<ModPortraitDto> Portraits);
public sealed record ModSpeciesModelParams(string Id, string SpeciesId, string Sex = "male");

/// <summary>One bone of a rig edit (Unity space, parent-relative): move x,y,z; rotate x,y,z,w; scale x,y,z.</summary>
public sealed record ModRigBone(string Bone, float[] Move, float[] Rotate, float[] Scale)
{
    public static IReadOnlyList<ModRigBone>? Of(IReadOnlyDictionary<string, Tyrant.Framework.Core.RigOffset>? rig) =>
        rig is not { Count: > 0 } ? null : rig.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new ModRigBone(p.Key,
            [p.Value.Move.X, p.Value.Move.Y, p.Value.Move.Z], [p.Value.Rotate.X, p.Value.Rotate.Y, p.Value.Rotate.Z, p.Value.Rotate.W],
            [p.Value.Scale.X, p.Value.Scale.Y, p.Value.Scale.Z])).ToList();
}

/// <summary>mods.rig: a species' rig edit (Skin null) or a skin's.</summary>
public sealed record ModRigParams(string Id, string Target, string? Skin = null);

/// <summary>A rig edit as the model and skin pages show it: its bones, whether it has a model of its own, and Check's findings.</summary>
public sealed record ModRigView(IReadOnlyList<ModRigBone> Bones, bool HasModel, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

public sealed record ModClearRigParams(string Id, string Revision, string Target, string? Skin = null);

/// <summary>One converted level of detail: its .tmesh, its vertices, 32-bit indices, and the game LOD's vertices.</summary>
public sealed record ModModelLodDto(string File, int Vertices, bool Index32, int Vanilla);

/// <summary>
/// A model replacement (Skin null: the species'); Stale: its .glb or rig edit changed since it was built; Origin: the user's own
/// .glb it was added from, OriginChanged: that file changed since (a re-export to import again). File "" is a rig edit on the
/// game's own mesh (no model); Rig: the rig edit, if any.
/// </summary>
public sealed record ModModelDto(string Target, string? Skin, string File, IReadOnlyList<ModModelLodDto> Lods, IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings, bool Stale, string? Origin, bool OriginChanged, IReadOnlyList<ModRigBone>? Rig = null);

/// <summary>Revision is null from the Assets tab (no editor open); Target or PrefabRef names the species, Skin gives a skin its own model.</summary>
/// <summary>Rig: what to do with the destination's rig edit when the model brings its own: "auto" (null), "useFile" or "keepCurrent".</summary>
public sealed record ModReplaceModelParams(string Id, string File, string? Revision = null, string? Target = null, string? PrefabRef = null, string? Skin = null,
    string? Rig = null);

public sealed record ModReadModelRigParams(string Id, string File, string? Target = null, string? PrefabRef = null, string? Skin = null);

/// <summary>
/// The rig edit a model file brings: Source "gameSkeleton" | "bones" | "rigFile" | "saved"; Bones the rig edit read from it; Current the
/// destination's own; Question "none" | "keepOrRemove" | "useOrKeep" (what to ask); Changes whether adding the model (auto) changes the
/// destination's rig edit; Errors the rig rules' errors for auto's choice, ErrorsIfUseFile / ErrorsIfKeep for "useFile" / "keepCurrent"
/// (errors refuse that choice); RigFile the .rig.json's file name when it was used.
/// </summary>
public sealed record ModModelRigPreviewDto(string Source, IReadOnlyList<ModRigBone> Bones, IReadOnlyList<ModRigBone>? Current, string Question, bool Changes,
    IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, string? RigFile, IReadOnlyList<string> ErrorsIfUseFile, IReadOnlyList<string> ErrorsIfKeep);

public sealed record ModRemoveModelParams(string Id, string Revision, string Target, string? Skin = null);

public sealed record ModRebuildModelsParams(string Id, string Revision);

/// <summary>Models the mod no longer uses (old imports), with the size of all their files.</summary>
public sealed record ModUnusedModels(IReadOnlyList<string> Files, long Bytes);

public sealed record ModRemoveUnusedModelsParams(string Id, string Revision);

public sealed record ModModelPreviewParams(string Id, string Target, string? Skin = null);

public sealed record ModModelPreviewLod(string File, int Vertices);

/// <summary>A replacement model as .glb files (one per LOD) on the game's skeleton, and the materials the viewer dresses.</summary>
public sealed record ModModelPreview(string PrefabRef, IReadOnlyList<ModModelPreviewLod> Lods, IReadOnlyList<Tyrant.Rpc.Assets.PreviewMaterial> Materials);

public sealed record ModReplacementDto(string Texture, string? Key, string? Guid, string File);

/// <summary>A whole mod for the editor. Revision: SHA-256 of mod.json, sent back with every change; ManifestJson: the file itself (undo).</summary>
public sealed record ModDetail(string Id, string Name, string Version, string? Author, string? Description, string Dir, string Revision,
    string ManifestJson, IReadOnlyList<ModReplacementDto> Replace, IReadOnlyList<ModSkinDto> Skins, IReadOnlyList<ModModelDto> Models,
    IReadOnlyList<ModSoundDto> Sounds, string FilesStamp = "", IReadOnlyDictionary<string, string>? PrefabFiles = null,
    IReadOnlyList<ModPrefabTargetDto>? PrefabTargets = null, IReadOnlyList<ModSpeciesUseDto>? UsesSpeciesFrom = null, IReadOnlyList<ModSpeciesMaterialsDto>? SpeciesMaterials = null,
    IReadOnlyList<ModVanillaSkinMaterialsDto>? VanillaSkinMaterials = null, IReadOnlyDictionary<string, string>? MaterialFiles = null,
    IReadOnlyDictionary<string, string>? SizeFiles = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? SkinOrders = null,
    IReadOnlyList<ModSpeciesLightingDto>? SpeciesLighting = null, IReadOnlyList<ModVanillaSkinLightingDto>? VanillaSkinLighting = null);

/// <summary>A species' lighting block as materials.json writes it.</summary>
public sealed record ModSpeciesLightingDto(string Species, string LightingJson);

/// <summary>A vanilla skin's lighting block as materials.json writes it.</summary>
public sealed record ModVanillaSkinLightingDto(string Species, string Skin, string LightingJson);

/// <summary>mods.setLighting: exactly one of Skin, Species, VanillaSkin ("&lt;species&gt;/&lt;skin name&gt;"); Lighting null or {} removes it.</summary>
public sealed record ModSetLightingParams(string Id, string Revision, string? Skin = null, string? Species = null, string? VanillaSkin = null, string? Lighting = null);

public sealed record ModLightingInfoParams(string Id, string? Skin = null, string? Species = null, string? VanillaSkin = null);

/// <summary>A game lighting profile: its asset name, plain name, its six values as a lighting block, and the species whose own profile it is.</summary>
public sealed record ModLightingPresetDto(string Asset, string Name, string ValuesJson, IReadOnlyList<string> UsedBy);

/// <summary>
/// What the Lighting panel needs: the game's presets, what applies under this owner (InheritedValuesJson null: no profile;
/// InheritedFrom "species" | "game" | "none"), the slots the game, this mod and the other enabled mods need, and Problem (no
/// lighting in the dump).
/// </summary>
public sealed record ModLightingInfo(IReadOnlyList<ModLightingPresetDto> Presets, string? InheritedValuesJson, string InheritedFrom,
    int SlotsGame, int SlotsThisMod, int SlotsOtherMods, string? Problem);

public sealed record ModSpeciesUseDto(string ModId, string? ModName, int Skins, bool InWorkspace, bool Installed, bool Enabled);

/// <summary>A sound replacement: Species or Skin set = only that species or skin hears it; neither = everyone.</summary>
public sealed record ModSoundDto(string Event, string Name, string Group, string? Species, string? Skin, IReadOnlyList<string> Files, double Volume, double AgePitch,
    double? Chance);

/// <summary>Revision is null from the species panel (no editor open). Files are audio files anywhere; they are copied into the mod.</summary>
public sealed record ModReplaceSoundParams(string Id, string Event, IReadOnlyList<string> Files, string? Revision = null, string? Species = null,
    string? Skin = null, double? Volume = null, double? AgePitch = null, double? Chance = null, bool LikeGame = false);

/// <summary>One game sound and its files, for mods.replaceSounds.</summary>
public sealed record ModSoundFilesDto(string Event, IReadOnlyList<string> Files);

/// <summary>Several sounds replaced in one edit (a sound pack's folder), all for the same species, skin or everyone.</summary>
public sealed record ModReplaceSoundsParams(string Id, string Revision, IReadOnlyList<ModSoundFilesDto> Sounds, string? Species = null, string? Skin = null);

public sealed record ModRemoveSoundParams(string Id, string Revision, string Event, string? Species = null, string? Skin = null);

/// <summary>Species/Skin pick the replacement; NewSpecies, NewSkin or ForEveryone move it to another scope.</summary>
public sealed record ModSetSoundParams(string Id, string Revision, string Event, string? Species = null, string? Skin = null, double? Volume = null,
    double? AgePitch = null, string? NewSpecies = null, string? NewSkin = null, bool? ForEveryone = null, double? Chance = null, bool LikeGame = false);

public sealed record ModSetDetailsParams(string Id, string Revision, string Name, string Version, string? Author = null, string? Description = null);

public sealed record ModRenameSkinParams(string Id, string Revision, string Skin, string Name);

public sealed record ModRemoveSkinParams(string Id, string Revision, string Skin, bool DeleteFiles = false);

/// <summary>One skin's place in the editor's list: its id and group (null: none).</summary>
public sealed record ModSkinPlace(string Id, string? Group = null);

/// <summary>Order: every skin of the mod once, in the new order (mods.arrangeSkins).</summary>
public sealed record ModArrangeSkinsParams(string Id, string Revision, IReadOnlyList<ModSkinPlace> Order);

/// <summary>RemoveFromGame: also remove the installed copy (refused while the game runs).</summary>
public sealed record ModDeleteParams(string Id, bool RemoveFromGame = true);

/// <summary>Colors: the skin's "colors" JSON, or null to remove them.</summary>
public sealed record ModSetColorsParams(string Id, string Revision, string Skin, string? Colors = null);

/// <summary>Png null: use the base skin's texture for that slot.</summary>
public sealed record ModSetSkinFileParams(string Id, string Revision, string Skin, string Sex, string Slot, string? Png = null);

/// <summary>Copies the base skin's texture for the slot into the skin, to edit.</summary>
public sealed record ModCopyBaseFileParams(string Id, string Revision, string Skin, string Sex, string Slot);

public sealed record ModSetThumbnailParams(string Id, string Revision, string Skin, string? Png = null);

public sealed record ModRemoveReplacementParams(string Id, string Revision, string Texture);

/// <summary>Variant: normal, albino, melanistic or leucistic. Colors null: the skin's saved colours.</summary>
public sealed record ModColorPreviewParams(string Id, string Skin, string? Colors = null, string Variant = "normal", string Sex = "male", int Seed = 1, int Count = 6, int Size = 256);

public sealed record ModPreviewFiles(IReadOnlyList<string> Files);

/// <summary>Sex: male, female or infant (a mutation's colours the skin leaves unset come from that sex's base asset; infants use the male one).</summary>
public sealed record ModSampleColorsParams(string Id, string Skin, string? Colors = null, string Variant = "normal", int Seed = 1, string Sex = "male");

/// <summary>One animal's colours (#rrggbb, null = keep the texture), the same as the 2D strip's first animal with that seed.</summary>
public sealed record ModSampledColors(string? A, string? B, string? Secondary, string? Eye, float Strength, float Softness, float Hue, float Saturation, float Value);

/// <summary>Sex: male, female or infant.</summary>
public sealed record ModSkinModelParams(string Id, string Skin, string Sex = "male", int? Lod = null, bool Strict = false);

/// <summary>
/// The species prefab to preview and the skin's maps (diffuse, normal, extra, pattern) as PNG files. OwnModel: the model the skin
/// wears in this mod (its own, else the mod's species replacement), shown instead of the prefab; null for the game's model.
/// </summary>
public sealed record ModSkinModel(string PrefabRef, IReadOnlyDictionary<string, string> Maps, ModSkinOwnModel? OwnModel = null);

/// <summary>The replacement model's LOD 0 preview (.glb in the preview cache) and its materials.</summary>
public sealed record ModSkinOwnModel(string File, IReadOnlyList<Tyrant.Rpc.Assets.PreviewMaterial> Materials);

public sealed record ModThumbnailParams(string Id, string File, int Size = 96);

public sealed record ModThumbnailResult(string? File);

/// <summary>File null sets the mod's own compression; Mode null (with a File) clears that texture's override. Mode: "auto" | "bc7".</summary>
public sealed record ModSetCompressionParams(string Id, string Revision, string? File, string? Mode);

/// <summary>Kind: "colour" | "normal" | "mask"; Mode: "auto" | "bc7"; Format: "DXT1" | "DXT5" | "BC7"; Override: this texture's mode is its own.</summary>
public sealed record ModTextureDto(string File, string Kind, string Mode, bool Override, string Format, int Width, int Height, long Bytes);

/// <summary>Pack: the workspace folder's textures.tpack against the PNGs, "none" (nothing to cook), "missing", "stale" or "current"; PackBytes: its size (0 without one).</summary>
public sealed record ModTexturesResult(string Compression, IReadOnlyList<ModTextureDto> Textures, long TotalBytes, string Pack = "none", long PackBytes = 0);

/// <summary>Path: the workspace's textures.tpack; null when the mod has nothing to cook.</summary>
public sealed record ModCookResult(string Message, string? Path);

/// <summary>Exactly one of Skin, Species and VanillaSkin ("&lt;species&gt;/&lt;skin name&gt;"); Materials is the "materials" JSON (null or {} removes it).</summary>
public sealed record ModSetMaterialsParams(string Id, string Revision, string? Skin = null, string? Species = null, string? Materials = null, string? VanillaSkin = null);

/// <summary>Part is "ramp", "mask", "furMask" or "furInfantMask"; Png null removes the file from the material's settings.</summary>
public sealed record ModSetMaterialFileParams(string Id, string Revision, string Material, string Part, string? Skin = null, string? Species = null, string? Png = null,
    string? VanillaSkin = null);

public sealed record ModMaterialInfoParams(string Id, string? Skin = null, string? Species = null, string? VanillaSkin = null);

/// <summary>Kind is number|color|vector; Components is how many numbers a vector holds (2 lets 2 to 4 through, 3 means exactly 3; 0 for the other kinds); Inherited is the JSON text of the value below the edited layer; Source is game|species|starting skin|default; Removed: the game no longer has this setting, so it does nothing.</summary>
public sealed record ModMaterialProperty(string Key, string Group, string Label, string Kind, float Min, float Max, string? Inherited, string Source, int Components = 0, bool Removed = false);

/// <summary>
/// GameIridescence: a skin's vanilla base skin's own iridescence strength in the game (0 when it has none; the stronger sex), the
/// baseline below every mod layer; null for a species page or when the data dump cannot tell. GameHasRamp: the game material has
/// its own ramp (and so its own shaping). InheritedFurJson: the "fur" block below the edited layer (masks, grow), as JSON; null
/// when no layer below sets one.
/// </summary>
public sealed record ModMaterialInfo(string Name, string Animal, IReadOnlyList<ModMaterialProperty> Properties, string? InheritedIridescenceJson,
    float? GameIridescence, bool GameHasRamp, string? Problem, string? InheritedFurJson = null);

public sealed record ModMaterialPreviewParams(string Id, string? Skin = null, string? Species = null, string? Materials = null, string Sex = "male", string? VanillaSkin = null);

/// <summary>
/// Ramp and Mask are files in the preview cache the app may load (null: none). Smoothness multiplies the extra map's smoothness:
/// the mod's _Smoothness over the game material's (the mod's value itself when the game has none, or 0); null when no draft or
/// mod layer sets _Smoothness (the extra map's own is kept).
/// </summary>
public sealed record ModMaterialPreview(bool On, float Strength, float Scale, float Power, float Bias, string? Ramp, string? Mask,
    IReadOnlyList<float> MaskSt, float? Smoothness);

public sealed record ModThinFilmParams(double Thickness, double Index = 1.56, int Count = 32);

/// <summary>A vanilla species a Material card can start from: its game id and the name the game shows.</summary>
public sealed record ModSpeciesPresetDto(string Species, string Name);

/// <summary>The species whose skins shimmer (Iridescence) and those with fur (Fur), by name; Problem says why both are empty (no data dump).</summary>
public sealed record ModSpeciesPresets(IReadOnlyList<ModSpeciesPresetDto> Iridescence, IReadOnlyList<ModSpeciesPresetDto> Fur, string? Problem);

/// <summary>Kind: "iridescence" or "fur". Target: the species the look is for (a mask is kept only on the same species).</summary>
public sealed record ModSpeciesPresetParams(string Species, string Kind, string? Target = null);

/// <summary>
/// MaterialJson: one material's block as materials.json writes it, holding only what the preset sets (the species' ramp and mask
/// by reference, its numbers); the app merges it into its draft.
/// </summary>
public sealed record ModSpeciesPreset(string Species, string Name, string MaterialJson);

public sealed record ModThinFilm(IReadOnlyList<string> Stops);

/// <summary>A species' "materials" JSON (set in its models entry).</summary>
public sealed record ModSpeciesMaterialsDto(string Species, string MaterialsJson);

/// <summary>A vanilla skin's "materials" JSON (Skin is its name in the game).</summary>
public sealed record ModVanillaSkinMaterialsDto(string Species, string Skin, string MaterialsJson);

public sealed record ModVanillaSkinsParams(string Id, string Species);

/// <summary>The names of a species' vanilla skins in the game data, for the "Add" picker.</summary>
public sealed record ModVanillaSkinList(IReadOnlyList<string> Names);
