using Tyrant.Core.Errors;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Mods;

/// <summary>How many of the game's 15 lighting slots the game's own profiles, this mod and the other enabled mods need.</summary>
public sealed record LightingSlotUse(int Game, int ThisMod, int OtherMods)
{
    public int Used => Game + ThisMod + OtherMods;
}

public sealed partial class ModProject
{
    /// <summary>
    /// Sets an owner's lighting (the "lighting" block of its materials.json); null, "null" or {} removes it. The owner's
    /// materials stay. Refused blocks change nothing.
    /// </summary>
    public void SetLighting(MaterialOwner owner, string? lightingJson)
    {
        owner = Canonical(owner);
        var label = owner.Kind == MaterialOwnerKind.Skin ? owner.SkinId! : owner.Kind == MaterialOwnerKind.Species ? owner.Species! : owner.Species + "/" + owner.SkinName;
        LightingSettings? lighting;
        try
        {
            lighting = string.IsNullOrWhiteSpace(lightingJson) ? null
                : LightingJson.Parse(Json.Parse(lightingJson), OwnerLabel(owner), owner.Kind != MaterialOwnerKind.Species);
        }
        catch (Exception ex) when (ex is ManifestException or FormatException)
        {
            throw new TyrantException(TyrantErrorCode.ModInvalid, $"The lighting of '{label}' cannot be saved: {ex.Message}");
        }
        if (lighting is { IsEmpty: true }) lighting = null;
        switch (owner.Kind)
        {
            case MaterialOwnerKind.Skin:
                Skin(owner.SkinId!).Lighting = lighting;
                break;
            case MaterialOwnerKind.Species:
                if (lighting is null) Manifest.SpeciesLighting.Remove(owner.Species!);
                else Manifest.SpeciesLighting[owner.Species!] = lighting;
                break;
            default:
                var key = owner.Species + "/" + owner.SkinName;
                if (lighting is null) Manifest.VanillaSkinLighting.Remove(key);
                else Manifest.VanillaSkinLighting[key] = lighting;
                break;
        }
        Save();
    }

    /// <summary>This mod's lighting for an owner (species and vanilla skins in any case); null for none.</summary>
    public LightingSettings? LightingOf(MaterialOwner owner) => MaterialFolders.LightingOf(Manifest, Canonical(owner));

    /// <summary>"Skin "x"", "Species "x"" or "Vanilla skin "s/k"", as messages name an owner.</summary>
    public static string OwnerLabel(MaterialOwner owner) => owner.Kind switch
    {
        MaterialOwnerKind.Skin => $"Skin \"{owner.SkinId}\"",
        MaterialOwnerKind.Species => $"Species \"{owner.Species}\"",
        _ => $"Vanilla skin \"{owner.Species}/{owner.SkinName}\"",
    };

    /// <summary>Every lighting block of a mod resolved against the game data: the owner's label and the choice it makes.</summary>
    public static IEnumerable<(string Owner, LightingSettings Block, LightingChoice Choice)> ResolveLighting(LightingCatalogData catalog, ModManifest manifest, List<string>? warnings = null)
    {
        warnings ??= [];
        LightingChoice? Preset(string name) => LightingCatalog.Preset(catalog, name);
        var species = new Dictionary<string, LightingChoice>(StringComparer.OrdinalIgnoreCase);
        LightingChoice SpeciesNow(string id) => species.TryGetValue(id, out var c) ? c : LightingCatalog.SpeciesChoice(catalog, id);
        LightingChoice? Like(string id) => SpeciesNow(id);
        var result = new List<(string, LightingSettings, LightingChoice)>();
        foreach (var (id, block) in manifest.SpeciesLighting.OrderBy(p => p.Value.From?.Species != null ? 1 : 0))
        {
            var label = $"Species \"{id}\"";
            var below = LightingCatalog.SpeciesChoice(catalog, id);
            var choice = LightingResolver.Resolve(block, below, Preset, Like, label, warnings);
            species[id] = choice.Kind == LightingChoiceKind.Unchanged ? below : choice;
            result.Add((label, block, choice));
        }
        foreach (var skin in manifest.Skins)
            if (skin.Lighting is { IsEmpty: false } block)
                result.Add(($"Skin \"{skin.Id}\"", block, LightingResolver.Resolve(block, SpeciesNow(skin.Species), Preset, Like, $"Skin \"{skin.Id}\"", warnings)));
        foreach (var (key, block) in manifest.VanillaSkinLighting)
        {
            var slash = key.IndexOf('/');
            var below = slash > 0 ? SpeciesNow(key[..slash]) : LightingChoice.NoProfile;
            result.Add(($"Vanilla skin \"{key}\"", block, LightingResolver.Resolve(block, below, Preset, Like, $"Vanilla skin \"{key}\"", warnings)));
        }
        return result;
    }

    /// <summary>
    /// The slots the game's own profiles (the distinct profiles its species use, plus presets mods name), this mod's own values and
    /// the other enabled mods' own values (those this mod does not already count) need.
    /// </summary>
    public static LightingSlotUse SlotUse(LightingCatalogData catalog, ModManifest thisMod, IEnumerable<ModManifest> otherEnabled)
    {
        var others = otherEnabled.ToList();
        var game = new HashSet<string>(catalog.SpeciesProfile.Values.OfType<string>(), StringComparer.Ordinal);
        HashSet<string> Custom(ModManifest m)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (_, _, choice) in ResolveLighting(catalog, m))
                if (choice.Kind == LightingChoiceKind.Custom) keys.Add(choice.Values!.Key());
                else if (choice.Kind == LightingChoiceKind.Game) game.Add(choice.Profile!);
            return keys;
        }
        var mine = Custom(thisMod);
        var theirs = new HashSet<string>(others.SelectMany(Custom), StringComparer.Ordinal);
        theirs.ExceptWith(mine);
        return new LightingSlotUse(game.Count, mine.Count, theirs.Count);
    }
}
