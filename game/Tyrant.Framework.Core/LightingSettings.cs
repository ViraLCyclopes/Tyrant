using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tyrant.Framework.Core
{
    /// <summary>One of a lighting profile's numbers: its materials.json key, its label and help, the game's range and default.</summary>
    public sealed record LightingField(string Key, string Label, float Min, float Max, float Default, string Info);

    /// <summary>The settings of the game's AnimalLightingProfile (added in the December 2026 update), with the game's ranges.</summary>
    public static class LightingFields
    {
        public static IReadOnlyList<LightingField> Numbers { get; } = new[]
        {
            new LightingField("furSheen", "Fur sheen", 0f, 1f, 0f,
                "A sheen along the fur that replaces the normal highlight. It only shows where the fur map has fur."),
            new LightingField("sheenIntensity", "Sheen intensity", 0f, 8f, 1f, "How bright the fur sheen is."),
            new LightingField("sheenSharpness", "Sheen sharpness", 0f, 1f, 0.6f,
                "High values narrow the sheen into a band across the fur; low values spread it over the whole coat."),
            new LightingField("translucency", "Translucency", 0f, 1f, 0f,
                "How much light shows through the animal when it is backlit, with a softer light wrap."),
            new LightingField("viewDependency", "View dependency", 0f, 1f, 0.8f,
                "How tightly the light that shows through gathers around the direction of the light."),
        };

        public const string ColourKey = "translucencyColor";
        public const string ColourLabel = "Translucency colour";
        public const string ColourInfo = "The colour of the light that shows through.";

        public static LightingField? Find(string key) => Numbers.FirstOrDefault(f => f.Key == key);

        /// <summary>A game profile's plain name: "AnimalLighting_ShortPelt" → "Short pelt".</summary>
        public static string PlainName(string asset)
        {
            var name = asset.StartsWith("AnimalLighting_", StringComparison.Ordinal) ? asset.Substring("AnimalLighting_".Length) : asset;
            var words = new List<string>();
            var current = "";
            foreach (var c in name)
            {
                if (char.IsUpper(c) && current.Length > 0)
                {
                    words.Add(current);
                    current = "";
                }
                current += c;
            }
            if (current.Length > 0) words.Add(current);
            return string.Join(" ", words.Select((w, i) => i == 0 ? w : w.ToLowerInvariant()));
        }
    }

    /// <summary>A complete set of lighting values, as a profile holds them.</summary>
    public sealed class LightingValues
    {
        public float FurSheen { get; set; }
        public float SheenIntensity { get; set; }
        public float SheenSharpness { get; set; }
        public float Translucency { get; set; }
        public float ViewDependency { get; set; }
        public Rgb TranslucencyColor { get; set; }

        /// <summary>A new profile's values in the game (the class's defaults).</summary>
        public static LightingValues GameDefaults() => new LightingValues
        {
            FurSheen = 0f, SheenIntensity = 1f, SheenSharpness = 0.6f, Translucency = 0f, ViewDependency = 0.8f, TranslucencyColor = new Rgb(1f, 1f, 1f),
        };

        public float Get(string key) => key switch
        {
            "furSheen" => FurSheen,
            "sheenIntensity" => SheenIntensity,
            "sheenSharpness" => SheenSharpness,
            "translucency" => Translucency,
            "viewDependency" => ViewDependency,
            _ => throw new ArgumentException($"Unknown lighting value \"{key}\".", nameof(key)),
        };

        public void Set(string key, float value)
        {
            switch (key)
            {
                case "furSheen": FurSheen = value; break;
                case "sheenIntensity": SheenIntensity = value; break;
                case "sheenSharpness": SheenSharpness = value; break;
                case "translucency": Translucency = value; break;
                case "viewDependency": ViewDependency = value; break;
                default: throw new ArgumentException($"Unknown lighting value \"{key}\".", nameof(key));
            }
        }

        /// <summary>Stable text for equality: two owners with the same key share one profile (one slot).</summary>
        public string Key() =>
            string.Join(" ", LightingFields.Numbers.Select(f => Get(f.Key).ToString("R", CultureInfo.InvariantCulture))) + " " + TranslucencyColor;

        public LightingValues Copy() => new LightingValues
        {
            FurSheen = FurSheen, SheenIntensity = SheenIntensity, SheenSharpness = SheenSharpness, Translucency = Translucency,
            ViewDependency = ViewDependency, TranslucencyColor = TranslucencyColor,
        };
    }

    /// <summary>Where a lighting block starts: a game profile by asset name, no profile, or another species' profile (exactly one).</summary>
    public sealed class LightingStart
    {
        public string? Profile { get; set; }
        public bool None { get; set; }
        public string? Species { get; set; }
    }

    /// <summary>
    /// An owner's "lighting" block (materials.json): Same as species (skins only), or where it starts and the values it changes.
    /// A value left out comes from the start.
    /// </summary>
    public sealed class LightingSettings
    {
        public bool SameAsSpecies { get; set; }
        public LightingStart? From { get; set; }
        public float? FurSheen { get; set; }
        public float? SheenIntensity { get; set; }
        public float? SheenSharpness { get; set; }
        public float? Translucency { get; set; }
        public float? ViewDependency { get; set; }
        public Rgb? TranslucencyColor { get; set; }

        public bool HasValues => LightingFields.Numbers.Any(f => Get(f.Key) != null) || TranslucencyColor != null;

        public bool IsEmpty => !SameAsSpecies && From == null && !HasValues;

        public float? Get(string key) => key switch
        {
            "furSheen" => FurSheen,
            "sheenIntensity" => SheenIntensity,
            "sheenSharpness" => SheenSharpness,
            "translucency" => Translucency,
            "viewDependency" => ViewDependency,
            _ => throw new ArgumentException($"Unknown lighting value \"{key}\".", nameof(key)),
        };

        public void Set(string key, float? value)
        {
            switch (key)
            {
                case "furSheen": FurSheen = value; break;
                case "sheenIntensity": SheenIntensity = value; break;
                case "sheenSharpness": SheenSharpness = value; break;
                case "translucency": Translucency = value; break;
                case "viewDependency": ViewDependency = value; break;
                default: throw new ArgumentException($"Unknown lighting value \"{key}\".", nameof(key));
            }
        }

        /// <summary>A copy of <paramref name="start"/> with this block's values over it.</summary>
        public LightingValues ApplyTo(LightingValues start)
        {
            var result = start.Copy();
            foreach (var field in LightingFields.Numbers)
                if (Get(field.Key) is float value) result.Set(field.Key, value);
            if (TranslucencyColor is Rgb colour) result.TranslucencyColor = colour;
            return result;
        }
    }

    /// <summary>The "lighting" key of a materials.json, read and written.</summary>
    public static class LightingJson
    {
        public const string Key = "lighting";
        private const string SpeciesValue = "species";
        private const string NoneValue = "none";

        /// <summary>Null when absent or null. Throws <see cref="ManifestException"/> (the owner first) for anything a load rejects.</summary>
        public static LightingSettings? Parse(object? value, string owner, bool skinLevel)
        {
            if (value == null) return null;
            if (value is string text)
            {
                if (text != SpeciesValue) throw new ManifestException($"{owner}: \"{Key}\" must be an object, or \"{SpeciesValue}\" on a skin.");
                if (!skinLevel) throw new ManifestException($"{owner}: \"{Key}\": \"{SpeciesValue}\" (Same as species) is only for a skin.");
                return new LightingSettings { SameAsSpecies = true };
            }
            if (!(value is Dictionary<string, object?> map)) throw new ManifestException($"{owner}: \"{Key}\" must be an object.");
            var known = new[] { "from" }.Concat(LightingFields.Numbers.Select(f => f.Key)).Concat(new[] { LightingFields.ColourKey }).ToArray();
            foreach (var key in map.Keys)
                if (!known.Contains(key)) throw new ManifestException($"{owner} has unknown key \"{Key}.{key}\" (use {string.Join(", ", known)}).");
            var settings = new LightingSettings();
            if (map.TryGetValue("from", out var from) && from != null) settings.From = Start(from, owner);
            foreach (var field in LightingFields.Numbers)
            {
                if (!map.TryGetValue(field.Key, out var number) || number == null) continue;
                var path = Key + "." + field.Key;
                if (!(number is double d)) throw new ManifestException($"{owner}: \"{path}\" must be a number from {Format(field.Min)} to {Format(field.Max)}.");
                if ((float)d < field.Min || (float)d > field.Max)
                    throw new ManifestException($"{owner}: \"{path}\" must be from {Format(field.Min)} to {Format(field.Max)} (got {Format((float)d)}).");
                settings.Set(field.Key, (float)d);
            }
            if (map.TryGetValue(LightingFields.ColourKey, out var colour) && colour != null)
            {
                if (!(colour is string hex) || !Rgb.TryParse(hex, out var rgb))
                    throw new ManifestException($"{owner}: \"{Key}.{LightingFields.ColourKey}\" must be a colour \"#rrggbb\".");
                settings.TranslucencyColor = rgb;
            }
            return settings;
        }

        private static LightingStart Start(object value, string owner)
        {
            if (value is string name && name.Trim().Length > 0)
                return name == NoneValue ? new LightingStart { None = true } : new LightingStart { Profile = name };
            if (value is Dictionary<string, object?> map && map.Count == 1 && map.TryGetValue("species", out var species)
                && species is string id && id.Trim().Length > 0)
                return new LightingStart { Species = id };
            throw new ManifestException($"{owner}: \"{Key}.from\" must be a game lighting profile's name, \"{NoneValue}\", or {{ \"species\": \"<id>\" }}.");
        }

        /// <summary>"species", a map, or null when there is nothing to write.</summary>
        public static object? ToJson(LightingSettings? settings)
        {
            if (settings == null || settings.IsEmpty) return null;
            if (settings.SameAsSpecies) return SpeciesValue;
            var map = new Dictionary<string, object?>();
            if (settings.From is { } from)
                map["from"] = from.None ? NoneValue : from.Species != null ? new Dictionary<string, object?> { ["species"] = from.Species } : (object?)from.Profile;
            foreach (var field in LightingFields.Numbers)
                if (settings.Get(field.Key) is float value) map[field.Key] = MaterialOverrides.Num(value);
            if (settings.TranslucencyColor is Rgb colour) map[LightingFields.ColourKey] = colour.ToString();
            return map;
        }

        /// <summary>What <see cref="Parse"/> would refuse once written; null when it reads back.</summary>
        public static string? Problem(LightingSettings settings, string owner, bool skinLevel)
        {
            try
            {
                Parse(Json.Parse(Json.Write(ToJson(settings))), owner, skinLevel);
                return null;
            }
            catch (ManifestException ex)
            {
                return ex.Message;
            }
            catch (FormatException ex)
            {
                return $"{owner}: {ex.Message}";
            }
        }

        private static string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);
    }
}
