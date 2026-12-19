using Tyrant.Core.Mods;
using Tyrant.Framework.Core;
using Tyrant.Rpc.Protocol;

namespace Tyrant.Rpc.Mods;

public sealed partial class ModsMethods
{
    [RpcMethod("mods.setLighting")]
    public ModDetail SetLighting(ModSetLightingParams p)
    {
        var owner = LightingOwner(p.Skin, p.Species, p.VanillaSkin);
        return Edit(p.Id, p.Revision, mod => mod.SetLighting(owner, p.Lighting),
            $"{(string.IsNullOrWhiteSpace(p.Lighting) ? "removed" : "set")} the lighting of '{p.Skin ?? p.VanillaSkin ?? p.Species}'");
    }

    [RpcMethod("mods.lightingInfo")]
    public ModLightingInfo LightingInfo(ModLightingInfoParams p)
    {
        var (ws, install) = session.Current();
        var mod = ModProject.Open(ws, p.Id);
        var owner = LightingOwner(p.Skin, p.Species, p.VanillaSkin);
        var catalog = LightingCatalog.Load(ws);
        var presets = catalog.Presets.Select(x => new ModLightingPresetDto(x.Asset, x.Name, ValuesJson(x.Values), x.UsedBy)).ToList();

        // What applies under this owner: for a skin its species' (this mod's block, else the game's), for a species the game's.
        var speciesId = owner.Kind == MaterialOwnerKind.Skin ? mod.Skin(owner.SkinId!).Species : owner.Species!;
        var game = LightingCatalog.SpeciesChoice(catalog, speciesId);
        LightingChoice below = game;
        var from = game.Kind == LightingChoiceKind.NoProfile ? "none" : "game";
        if (owner.Kind != MaterialOwnerKind.Species
            && ModProject.ResolveLighting(catalog, mod.Manifest).FirstOrDefault(r => r.Owner == $"Species \"{speciesId}\"" || string.Equals(r.Owner, $"Species \"{speciesId}\"", StringComparison.OrdinalIgnoreCase)) is { Owner: not null } own
            && own.Choice.Kind != LightingChoiceKind.Unchanged)
        {
            below = own.Choice;
            from = "species";
        }
        var others = Game.EnabledInLoadOrder(install).Where(x => x.Id != mod.Id).Select(x => x.Manifest);
        var use = ModProject.SlotUse(catalog, mod.Manifest, others);
        return new ModLightingInfo(presets, below.Values is { } v ? ValuesJson(v) : null, from, use.Game, use.ThisMod, use.OtherMods,
            catalog.HasLighting ? null : LightingCatalog.NoLighting);
    }

    private static MaterialOwner LightingOwner(string? skin, string? species, string? vanillaSkin)
    {
        OneOf(skin, species, vanillaSkin);
        if (skin is not null) return new MaterialOwner(MaterialOwnerKind.Skin, skin, null, null);
        if (vanillaSkin is not null)
        {
            var (s, k) = VanillaParts(vanillaSkin);
            return new MaterialOwner(MaterialOwnerKind.VanillaSkin, null, s, k);
        }
        return new MaterialOwner(MaterialOwnerKind.Species, null, species, null);
    }

    /// <summary>All six values as a lighting block's JSON.</summary>
    private static string ValuesJson(LightingValues values)
    {
        var settings = new LightingSettings { TranslucencyColor = values.TranslucencyColor };
        foreach (var field in LightingFields.Numbers) settings.Set(field.Key, values.Get(field.Key));
        return Json.Write(LightingJson.ToJson(settings));
    }

    private static string? LightingJsonOf(LightingSettings? lighting) => LightingJson.ToJson(lighting) is { } written ? Json.Write(written) : null;

    private static IReadOnlyList<ModSpeciesLightingDto>? SpeciesLightingOf(ModManifest m)
    {
        var list = m.SpeciesLighting.Where(x => !x.Value.IsEmpty).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => new ModSpeciesLightingDto(x.Key, LightingJsonOf(x.Value)!)).ToList();
        return list.Count == 0 ? null : list;
    }

    private static IReadOnlyList<ModVanillaSkinLightingDto>? VanillaSkinLightingOf(ModManifest m)
    {
        var list = m.VanillaSkinLighting.Where(x => !x.Value.IsEmpty).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x =>
        {
            var (species, skin) = VanillaParts(x.Key);
            return new ModVanillaSkinLightingDto(species, skin, LightingJsonOf(x.Value)!);
        }).ToList();
        return list.Count == 0 ? null : list;
    }
}
