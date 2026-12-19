using Tyrant.Core.Errors;
using Tyrant.Core.Mods;
using Tyrant.Core.Sounds;
using Tyrant.Core.Workspaces;
using Tyrant.Rpc.Protocol;

namespace Tyrant.Rpc.Mods;

/// <summary>mods.* for sound replacements: the species panel's Replace in a mod and the mod editor's Sounds section.</summary>
public sealed partial class ModsMethods
{
    /// <summary>Revision is null from the species panel (no editor open); volume and age pitch are optional first settings.</summary>
    [RpcMethod("mods.replaceSound")]
    public ModDetail ReplaceSound(ModReplaceSoundParams p)
    {
        var (ws, _) = session.Current();
        var mod = ModProject.Open(ws, p.Id, p.Revision);
        var entry = mod.ReplaceSound(p.Event, p.Files, p.Species, p.Skin);
        if (p.Volume is not null || p.AgePitch is not null || p.Chance is not null || p.LikeGame)
            mod.SetSound(entry.Event, entry.Species, entry.Skin, p.Volume, p.AgePitch, null, null, null, p.Chance, p.LikeGame);
        session.Log($"'{p.Id}' replaces {SoundCatalog.NameOf(entry.Event).ToLowerInvariant()} ({entry.Event}) {ModProject.ScopeText(entry.Species, entry.Skin)} with {entry.Files.Count} file(s).");
        return DetailOf(ws, mod);
    }

    /// <summary>All of a folder's matched sounds in one edit (one undo step in the editor); none when one cannot be used.</summary>
    [RpcMethod("mods.replaceSounds")]
    public ModDetail ReplaceSounds(ModReplaceSoundsParams p) =>
        Edit(p.Id, p.Revision, mod => mod.ReplaceSounds(p.Sounds.Select(s => new SoundFiles(s.Event, s.Files)).ToList(), p.Species, p.Skin),
            $"replaces {p.Sounds.Count} sound(s) {ModProject.ScopeText(Blank(p.Species), Blank(p.Skin))} from a folder");

    [RpcMethod("mods.removeSound")]
    public ModDetail RemoveSound(ModRemoveSoundParams p) =>
        Edit(p.Id, p.Revision, mod => mod.RemoveSound(p.Event, p.Species, p.Skin),
            $"no longer replaces {p.Event} {ModProject.ScopeText(Blank(p.Species), Blank(p.Skin))}");

    [RpcMethod("mods.setSound")]
    public ModDetail SetSound(ModSetSoundParams p) =>
        Edit(p.Id, p.Revision, mod => mod.SetSound(p.Event, p.Species, p.Skin, p.Volume, p.AgePitch, p.NewSpecies, p.NewSkin, p.ForEveryone, p.Chance, p.LikeGame),
            $"changed its replacement of {p.Event}");

    private static ModSoundDto SoundDto(Tyrant.Framework.Core.SoundReplacement s) =>
        new(s.Event, SoundCatalog.NameOf(s.Event), SoundCatalog.GroupOf(s.Event), s.Species, s.Skin, s.Files, s.Volume, s.AgePitch, s.Chance);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The dump's sound lists for Check; null without a dump (sounds are then checked without them).</summary>
    private static SoundCatalog? TrySounds(Workspace ws)
    {
        try
        {
            return SoundCatalog.Load(ws);
        }
        catch (TyrantException)
        {
            return null;
        }
    }

    /// <summary>Check as the Mods tab, Install and Export run it: the index, and the dump for skins and sounds when there is one.</summary>
    private ModCheckResult CheckMod(Workspace ws, Tyrant.Core.Install.GameInstall install, ModProject mod)
    {
        var m = mod.Manifest;
        var index = TryIndex(ws);
        var species = TrySpecies(ws);
        var others = m.Skins.Count > 0 || SpeciesUse.SoundsUseOtherMods(m) ? OtherModSpecies.Load(ws, Game.List(install), m.Id) : null;
        var rigSpecies = species is null ? null : ModProject.WithSpecies(species, m, others?.Species); // a skin's rig edit may be on a custom species
        Func<string, Tyrant.Core.Rigging.RigInfo?>? rigInfo = index is null || rigSpecies is null ? null : id =>
        {
            try
            {
                return Tyrant.Core.Rigging.RigInfoService.For(ws, install, index, rigSpecies, Options.AssetReader, id);
            }
            catch (TyrantException)
            {
                return null;
            }
        };
        var hasPrefabs = mod.PrefabTargets().Count > 0;
        // Size ranges are judged against every game species, so a mod that only sets them needs the list too.
        var checkSpecies = m.Species.Count > 0 || m.Skins.Count > 0 || m.Sounds.Count > 0 || hasPrefabs || mod.SizeTargets.Count > 0 ? species : null;
        Func<string, IReadOnlyList<PrefabFieldInfo>?>? prefabFields = !hasPrefabs || index is null || species is null ? null : target =>
        {
            try
            {
                return PrefabFields.Read(ws, install, index, ModProject.WithSpecies(species, m), Options.AssetReader, target);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return null;
            }
        };
        return ModChecker.ForGame(install).Check(mod, index, checkSpecies,
            m.Sounds.Count > 0 ? TrySounds(ws) : null, rigInfo, id => SpeciesDatabase.Template(ws, id), prefabFields,
            others, AnimalMaterialOf(install), SpeciesSizes.Facts(ws, mod), Tyrant.Core.Dumping.DumpManifestFile.MayIncludeModsIn(ws),
            LightingCatalog.Load(ws));
    }

    /// <summary>A prefab's animal material for Check; null when its bundle cannot be read (the name check is then skipped).</summary>
    private Func<Tyrant.Core.Assets.AssetIndex, Tyrant.Core.Assets.AssetRecord, AnimalMaterial?> AnimalMaterialOf(Tyrant.Core.Install.GameInstall install) => (index, prefab) =>
    {
        try
        {
            return AnimalMaterial.Of(install, Options.AssetReader, index, prefab);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    };
}
