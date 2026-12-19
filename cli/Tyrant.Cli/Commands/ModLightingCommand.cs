using System.ComponentModel;
using System.Globalization;
using Spectre.Console.Cli;
using Tyrant.Core.Errors;
using Tyrant.Core.Mods;
using Tyrant.Framework.Core;

namespace Tyrant.Cli.Commands;

/// <summary>tyrant mod lighting: show or set an owner's lighting (translucency, fur sheen), or list the game's presets.</summary>
public sealed class ModLightingCommand : Command<ModLightingCommand.Settings>
{
    public sealed class Settings : ModSettings
    {
        [CommandOption("--skin <SKIN-ID>")]
        [Description("A skin of this mod.")]
        public string? Skin { get; set; }
        [CommandOption("--species <SPECIES-ID>")]
        [Description("A species (the game's or this mod's).")]
        public string? Species { get; set; }
        [CommandOption("--vanilla-skin <VANILLA-SKIN>")]
        [Description("A game skin, as \"<species>/<skin name>\".")]
        public string? VanillaSkin { get; set; }
        [CommandOption("--from <START>")]
        [Description("Where it starts: a game preset's asset name (see --presets), \"none\", or \"species:<id>\".")]
        public string? From { get; set; }
        [CommandOption("--fur-sheen <N>")] [Description("0 to 1.")] public float? FurSheen { get; set; }
        [CommandOption("--sheen-intensity <N>")] [Description("0 to 8.")] public float? SheenIntensity { get; set; }
        [CommandOption("--sheen-sharpness <N>")] [Description("0 to 1.")] public float? SheenSharpness { get; set; }
        [CommandOption("--translucency <N>")] [Description("0 to 1.")] public float? Translucency { get; set; }
        [CommandOption("--view-dependency <N>")] [Description("0 to 1.")] public float? ViewDependency { get; set; }
        [CommandOption("--translucency-color <HEX>")] [Description("#rrggbb.")] public string? TranslucencyColor { get; set; }
        [CommandOption("--same-as-species")]
        [Description("A skin uses its species' lighting (skins only).")]
        public bool SameAsSpecies { get; set; }
        [CommandOption("--clear")]
        [Description("Remove the lighting.")]
        public bool Clear { get; set; }
        [CommandOption("--presets")]
        [Description("List the game's lighting presets.")]
        public bool Presets { get; set; }
    }

    public override int Execute(CommandContext context, Settings settings)
    {
        var (ws, _) = CliServices.OpenWorkspace(settings);
        if (settings.Presets)
        {
            var catalog = LightingCatalog.Load(ws);
            if (!catalog.HasLighting) Console.WriteLine(LightingCatalog.NoLighting);
            foreach (var preset in catalog.Presets) Console.WriteLine($"{preset.Name} ({preset.Asset})");
            return ExitCodes.Ok;
        }
        var owner = Owner(settings);
        var mod = ModProject.Open(ws, settings.Id);
        if (settings.Clear)
        {
            mod.SetLighting(owner, null);
            Console.WriteLine($"{ModProject.OwnerLabel(owner)}: lighting removed.");
            return ExitCodes.Ok;
        }
        var numbers = new (string Key, float? Value)[]
        {
            ("furSheen", settings.FurSheen), ("sheenIntensity", settings.SheenIntensity), ("sheenSharpness", settings.SheenSharpness),
            ("translucency", settings.Translucency), ("viewDependency", settings.ViewDependency),
        };
        var changes = settings.SameAsSpecies || settings.From is not null || settings.TranslucencyColor is not null || numbers.Any(n => n.Value is not null);
        if (!changes)
        {
            var current = mod.LightingOf(owner);
            Console.WriteLine(current is null ? $"{ModProject.OwnerLabel(owner)} has no lighting." : Json.Write(LightingJson.ToJson(current)));
            return ExitCodes.Ok;
        }
        // The flags change the block as it is (a copy: a refused edit changes nothing).
        var block = settings.SameAsSpecies ? new LightingSettings { SameAsSpecies = true }
            : LightingJson.Parse(Json.Parse(Json.Write(LightingJson.ToJson(mod.LightingOf(owner)))), "Lighting", true) ?? new LightingSettings();
        if (!settings.SameAsSpecies)
        {
            block.SameAsSpecies = false;
            if (settings.From is { } from)
                block.From = from == "none" ? new LightingStart { None = true }
                    : from.StartsWith("species:", StringComparison.Ordinal) ? new LightingStart { Species = from["species:".Length..] }
                    : new LightingStart { Profile = from };
            foreach (var (key, value) in numbers)
                if (value is float v) block.Set(key, v);
            if (settings.TranslucencyColor is { } hex)
                block.TranslucencyColor = Rgb.TryParse(hex, out var colour) ? colour
                    : throw new TyrantException(TyrantErrorCode.ModInvalid, $"--translucency-color must be a colour \"#rrggbb\" (got \"{hex}\").");
        }
        mod.SetLighting(owner, Json.Write(LightingJson.ToJson(block)));
        Console.WriteLine($"{ModProject.OwnerLabel(owner)}: lighting saved.");
        return ExitCodes.Ok;
    }

    private static MaterialOwner Owner(Settings s)
    {
        if ((s.Skin is null ? 0 : 1) + (s.Species is null ? 0 : 1) + (s.VanillaSkin is null ? 0 : 1) != 1)
            throw new TyrantException(TyrantErrorCode.ModInvalid, "Give --skin, --species or --vanilla-skin, only one.");
        if (s.Skin is not null) return new MaterialOwner(MaterialOwnerKind.Skin, s.Skin, null, null);
        if (s.Species is not null) return new MaterialOwner(MaterialOwnerKind.Species, null, s.Species, null);
        var slash = s.VanillaSkin!.IndexOf('/');
        if (slash <= 0 || slash == s.VanillaSkin.Length - 1)
            throw new TyrantException(TyrantErrorCode.ModInvalid, $"Name a vanilla skin as \"<species>/<skin name>\", not \"{s.VanillaSkin}\".");
        return new MaterialOwner(MaterialOwnerKind.VanillaSkin, null, s.VanillaSkin[..slash], s.VanillaSkin[(slash + 1)..]);
    }
}
