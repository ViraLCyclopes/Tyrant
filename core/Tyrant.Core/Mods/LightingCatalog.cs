using System.Text.Json;
using Tyrant.Core.Data;
using Tyrant.Core.Errors;
using Tyrant.Core.Workspaces;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Mods;

/// <summary>A game lighting profile from the dump: its asset name, plain name, values and the species that use it.</summary>
public sealed record LightingPresetInfo(string Asset, string Name, LightingValues Values, IReadOnlyList<string> UsedBy);

/// <summary>The game's lighting profiles and each species' own profile (null: none); HasLighting is false for a dump made before the December 2026 update.</summary>
public sealed record LightingCatalogData(IReadOnlyList<LightingPresetInfo> Presets, IReadOnlyDictionary<string, string?> SpeciesProfile, bool HasLighting)
{
    public static LightingCatalogData Empty { get; } = new([], new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase), false);
}

/// <summary>Reads the game's lighting profiles (translucency, fur sheen) from the player's game dump.</summary>
public static class LightingCatalog
{
    const string ProfileType = "PrehistoricKingdom.AnimalLightingProfile";
    const string AnimalType = "PrehistoricKingdom.AnimalData";

    /// <summary>The app's note when the dump has no lighting profiles.</summary>
    public const string NoLighting = "Your game data is from before the December 2026 update and has no lighting presets: on the Workspace tab click Run data dump. You can still set your own values.";

    public static LightingCatalogData Load(Workspace ws)
    {
        try
        {
            var store = DataStore.Open(ws);
            DataType profileType;
            try { profileType = store.FindType(ProfileType); }
            catch (TyrantException ex) when (ex.Code is TyrantErrorCode.AssetNotFound or TyrantErrorCode.AssetAmbiguous) { return LightingCatalogData.Empty; }
            var species = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var (_, root) in store.LoadAll(store.FindType(AnimalType)))
                    if (Prop(root, "speciesID", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() is { } speciesId)
                        species[speciesId] = Prop(root, "lightingProfile", out var link) ? RefName(link) : null;
            }
            catch (TyrantException ex) when (ex.Code is TyrantErrorCode.AssetNotFound or TyrantErrorCode.AssetAmbiguous) { }
            var presets = new List<LightingPresetInfo>();
            foreach (var (name, root) in store.LoadAll(profileType))
            {
                var users = species.Where(p => p.Value == name).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
                presets.Add(new LightingPresetInfo(name, PlainName(name), Values(root), users));
            }
            return new LightingCatalogData(presets.OrderBy(p => p.Asset, StringComparer.Ordinal).ToList(), species, presets.Count > 0);
        }
        catch (TyrantException ex) when (ex.Code is TyrantErrorCode.DataMissing or TyrantErrorCode.AssetNotFound)
        {
            return LightingCatalogData.Empty;
        }
    }

    public static string PlainName(string asset) => LightingFields.PlainName(asset);

    /// <summary>A game profile as a choice; null when the dump has none of that name.</summary>
    public static LightingChoice? Preset(LightingCatalogData catalog, string asset) =>
        catalog.Presets.FirstOrDefault(p => p.Asset == asset) is { } found ? LightingChoice.Game(found.Asset, found.Values) : null;

    /// <summary>A species' own profile as a choice (NoProfile when it has none or is unknown).</summary>
    public static LightingChoice SpeciesChoice(LightingCatalogData catalog, string speciesId) =>
        catalog.SpeciesProfile.TryGetValue(speciesId, out var name) && name is not null && Preset(catalog, name) is { } choice ? choice : LightingChoice.NoProfile;

    static LightingValues Values(JsonElement root)
    {
        var values = LightingValues.GameDefaults();
        foreach (var field in LightingFields.Numbers)
            if (Prop(root, field.Key, out var n) && n.ValueKind == JsonValueKind.Number) values.Set(field.Key, n.GetSingle());
        if (Prop(root, LightingFields.ColourKey, out var c) && Prop(c, "r", out var r) && Prop(c, "g", out var g) && Prop(c, "b", out var b)
            && r.ValueKind == JsonValueKind.Number && g.ValueKind == JsonValueKind.Number && b.ValueKind == JsonValueKind.Number)
            values.TranslucencyColor = new Rgb(r.GetSingle(), g.GetSingle(), b.GetSingle());
        return values;
    }

    static bool Prop(JsonElement value, string name, out JsonElement result)
    {
        result = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out result);
    }

    static string? RefName(JsonElement value) =>
        Prop(value, "$ref", out var r) && Prop(r, "name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
}
