using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// Whose rig edits take the time, for the performance report: one entry per mod's edit (a skin's own edit apart from its
    /// species'). All edited bones are worked on together, so the measured time is shared out by their number. All times are
    /// averages per frame.
    /// </summary>
    public sealed class RigCosts
    {
        /// <summary>This many edits are named; the rest is one line.</summary>
        public const int Shown = 8;

        private sealed class Edit
        {
            public string Name = "";
            public int Animals, Bones, Moved, Unlisted;
            public int All => Animals * Bones;
            public int Listed => Animals * (Bones - Unlisted);
        }

        private readonly Dictionary<(string, string, int, int), Edit> _edits = new Dictionary<(string, string, int, int), Edit>();

        /// <summary>All animals together, for each of the three steps a frame has.</summary>
        public double AnimationMs, GrowthMs, FinalMs;

        /// <summary>One animal with a rig edit.</summary>
        /// <param name="modId">The mod the edit is from.</param>
        /// <param name="target">The species or skin it is for.</param>
        /// <param name="bones">Bones the edit changes on this animal.</param>
        /// <param name="moved">Of them: only moved, neither turned nor scaled (these cost less).</param>
        /// <param name="unlisted">Of them: known not to be in the game's bone tree.</param>
        public void Add(string modId, string target, int bones, int moved, int unlisted)
        {
            var key = (modId, target, bones, moved);
            if (!_edits.TryGetValue(key, out var edit)) _edits[key] = edit = new Edit { Name = modId + " on " + target, Bones = bones, Moved = moved };
            edit.Animals++;
            edit.Unlisted = Math.Max(edit.Unlisted, unlisted); // not known yet on an animal placed just now
        }

        public IReadOnlyList<string> Lines()
        {
            if (_edits.Count == 0) return Array.Empty<string>();
            var bones = _edits.Values.Sum(e => e.All);
            var listed = _edits.Values.Sum(e => e.Listed); // the second step only works on these
            double Ms(Edit e) => (AnimationMs + FinalMs) * e.All / bones + GrowthMs * (listed == 0 ? (double)e.All / bones : (double)e.Listed / listed);
            var edits = _edits.Values.OrderByDescending(Ms).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
            int All(Func<Edit, int> of) => edits.Sum(e => e.Animals * of(e));
            var animals = edits.Sum(e => e.Animals);
            var lines = new List<string>
            {
                Say($"  Rig edits: {animals} {(animals == 1 ? "animal" : "animals")} with {All(e => e.Bones)} edited bones ({Kinds(All(e => e.Moved), All(e => e.Unlisted))}); {AnimationMs:0.00} ms after the animation, {GrowthMs:0.00} ms after growth, {FinalMs:0.00} ms at the end of the frame."),
            };
            foreach (var e in edits.Take(Shown))
                lines.Add(Say($"    {Ms(e):0.00} ms: {e.Name}, {e.Animals} {(e.Animals == 1 ? "animal" : "animals")} with {e.Bones} edited bones{(e.Animals == 1 ? "" : " each")} ({Kinds(e.Moved, e.Unlisted)})"));
            if (edits.Count > Shown) lines.Add(Say($"    {edits.Skip(Shown).Sum(Ms):0.00} ms: {edits.Count - Shown} more"));
            return lines;
        }

        private static string Kinds(int moved, int unlisted) => Say($"{moved} only moved, {unlisted} not on the game's bone list");

        private static string Say(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
