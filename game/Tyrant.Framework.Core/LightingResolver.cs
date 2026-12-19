using System;
using System.Collections.Generic;
using System.Linq;

namespace Tyrant.Framework.Core
{
    public enum LightingChoiceKind { Unchanged, FollowSpecies, NoProfile, Game, Custom }

    /// <summary>
    /// What an owner's lighting becomes: left as the game has it, a skin following its species, no profile, an existing game
    /// profile (no new slot), or Tyrant's own profile with these values.
    /// </summary>
    public sealed class LightingChoice
    {
        private LightingChoice(LightingChoiceKind kind, string? profile, LightingValues? values)
        {
            Kind = kind;
            Profile = profile;
            Values = values;
        }

        public LightingChoiceKind Kind { get; }

        /// <summary>The game profile's asset name (Game only).</summary>
        public string? Profile { get; }

        /// <summary>The values the animal shows (Game and Custom); null otherwise.</summary>
        public LightingValues? Values { get; }

        public static LightingChoice Unchanged { get; } = new LightingChoice(LightingChoiceKind.Unchanged, null, null);
        public static LightingChoice FollowSpecies { get; } = new LightingChoice(LightingChoiceKind.FollowSpecies, null, null);
        public static LightingChoice NoProfile { get; } = new LightingChoice(LightingChoiceKind.NoProfile, null, null);

        public static LightingChoice Game(string profile, LightingValues values) => new LightingChoice(LightingChoiceKind.Game, profile, values.Copy());

        public static LightingChoice Custom(LightingValues values) => new LightingChoice(LightingChoiceKind.Custom, null, values.Copy());
    }

    /// <summary>Turns an owner's lighting block into a <see cref="LightingChoice"/>, over what applies below it.</summary>
    public static class LightingResolver
    {
        /// <param name="below">What applies under this block: for a species the game's own, for a skin the species' resolved choice.</param>
        /// <param name="preset">A game profile name → its choice (Game); null when the game has none.</param>
        /// <param name="speciesProfile">A species id → that species' own resolved choice; null when unknown.</param>
        public static LightingChoice Resolve(LightingSettings? block, LightingChoice below, Func<string, LightingChoice?> preset,
            Func<string, LightingChoice?> speciesProfile, string owner, List<string> warnings)
        {
            if (block == null || block.IsEmpty) return LightingChoice.Unchanged;
            if (block.SameAsSpecies) return LightingChoice.FollowSpecies;
            var start = below;
            if (block.From is { } from)
            {
                if (from.None) start = LightingChoice.NoProfile;
                else if (from.Profile is string name)
                {
                    if (!(preset(name) is { } found))
                    {
                        warnings.Add($"{owner}: the game has no lighting preset \"{name}\"; it keeps the game's own lighting.");
                        return LightingChoice.Unchanged;
                    }
                    start = found;
                }
                else if (from.Species is string species)
                {
                    if (!(speciesProfile(species) is { } found))
                    {
                        warnings.Add($"{owner}: there is no species \"{species}\" to take lighting from; it keeps the game's own lighting.");
                        return LightingChoice.Unchanged;
                    }
                    start = found;
                }
            }
            if (!block.HasValues) return start;
            return LightingChoice.Custom(block.ApplyTo(start.Values ?? LightingValues.GameDefaults()));
        }
    }

    /// <summary>The game's lighting profile table: 16 slots, slot 0 meaning "no profile".</summary>
    public static class LightingSlots
    {
        public const int Usable = 15;

        /// <summary>Slots the choices need: distinct game profiles plus distinct sets of Tyrant values.</summary>
        public static int Count(IEnumerable<LightingChoice> assigned)
        {
            var slots = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in assigned)
                if (choice.Kind == LightingChoiceKind.Game) slots.Add("game:" + choice.Profile);
                else if (choice.Kind == LightingChoiceKind.Custom) slots.Add("custom:" + choice.Values!.Key());
            return slots.Count;
        }

        /// <summary>Null within the table; else which owners may lose their lighting (the game hands slots out by first use).</summary>
        public static string? Warning(int count, IEnumerable<string> customOwners) =>
            count <= Usable ? null
                : $"Lighting needs {count} profiles but the game has room for {Usable}: the animals shown last fall back to plain lighting. "
                  + $"Tyrant's own lighting is set on: {string.Join(", ", customOwners)}.";

        /// <summary>
        /// Slots in use or about to be: the game's table (its entries are never freed during a run, so a profile nothing wears now
        /// still holds one) plus the profiles worn that are not in it yet. Counting both never under-counts.
        /// </summary>
        public static int InUse(System.Collections.Generic.IEnumerable<object?> table, System.Collections.Generic.IEnumerable<object> worn)
        {
            var slots = new HashSet<object>(table.Skip(1).Where(p => p != null).Cast<object>(), ReferenceComparer.Instance);
            foreach (var profile in worn) slots.Add(profile);
            return slots.Count;
        }

        public static string Line(int used) => $"Lighting slots: {used} of {Usable} in use";
    }
}
