using System;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// The in-game editor's lighting edits for a whole skin or species: a preview until saved. Lighting is never per animal (the
    /// game has room for only 15 profiles at once).
    /// </summary>
    public sealed class LightingDraft
    {
        private readonly LookScope _scope;
        private string _saved;
        private LightingSettings _current;

        public LightingDraft(LookScope scope, LightingSettings? saved)
        {
            if (scope == LookScope.Animal) throw new InvalidOperationException("Lighting is set for a whole skin or species, not for one animal.");
            _scope = scope;
            _current = Parse(Text(saved));
            _saved = Text(_current);
        }

        public LightingSettings Current => _current;

        public bool IsDirty => Text(_current) != _saved;

        /// <summary>Where the block starts; null leaves it to the layer below.</summary>
        public void SetFrom(LightingStart? from)
        {
            _current.SameAsSpecies = false;
            _current.From = from;
        }

        /// <summary>On: the skin follows its species (its own start and values go). Skins only.</summary>
        public void SetSameAsSpecies(bool on)
        {
            if (_scope == LookScope.Species) throw new InvalidOperationException("Same as species is for a skin.");
            if (on) _current = new LightingSettings { SameAsSpecies = true };
            else _current.SameAsSpecies = false;
        }

        /// <summary>One of the five numbers by its key; null leaves it to the start.</summary>
        public void SetValue(string key, float? value)
        {
            _current.SameAsSpecies = false;
            _current.Set(key, value);
        }

        public void SetColour(Rgb? colour)
        {
            _current.SameAsSpecies = false;
            _current.TranslucencyColor = colour;
        }

        /// <summary>Back to the last saved block.</summary>
        public void Reset() => _current = Parse(_saved);

        public void MarkSaved() => _saved = Text(_current);

        // The JSON form is the comparison and the copy: what would be saved is what counts as a change.
        private static string Text(LightingSettings? settings) => Json.Write(LightingJson.ToJson(settings));

        private static LightingSettings Parse(string text) => LightingJson.Parse(Json.Parse(text), "Draft", true) ?? new LightingSettings();
    }
}
