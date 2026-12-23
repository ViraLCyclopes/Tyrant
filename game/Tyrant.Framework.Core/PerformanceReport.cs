using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// How long the game's main thread, its render thread and the graphics card worked on a frame, in ms; 0: not known. Unity's
    /// time for the card runs from the frame's first drawing to its last, so it can hold time in which the card only waited for
    /// the processor.
    /// </summary>
    public readonly struct FrameTimes
    {
        public FrameTimes(double main, double render, double card) => (Main, Render, Card) = (main, render, card);

        public double Main { get; }
        public double Render { get; }
        public double Card { get; }
    }

    /// <summary>What is read once per report; null where the game or Windows did not say.</summary>
    public sealed class PerformanceNumbers
    {
        /// <summary>The graphics card's own memory.</summary>
        public int CardMb;

        /// <summary>Graphics memory the whole game uses now, and what Windows lets it use before it moves things to slower memory.</summary>
        public long? GameBytes, AllowedBytes;

        /// <summary>Every texture Unity holds, the game's own too.</summary>
        public long? AllTextureBytes;

        /// <summary>In the last frame.</summary>
        public long? DrawCalls, Triangles;

        /// <summary>What limits the frame rate on purpose: Unity's vSyncCount (null: not known), the screen's rate (0: not known) and targetFrameRate.</summary>
        public int? VerticalSync;

        public double ScreenHz;
        public int FrameLimit;

        public long ModTextureBytes;
        public int ModTextures;

        /// <summary>Animals in the park and the vivarium.</summary>
        public int? Animals;

        public int ModSpeciesAnimals, ModSpecies, ModSkinAnimals;

        /// <summary>Whose rig edits took the time; null when no animal has one.</summary>
        public RigCosts? Rigs;
    }

    /// <summary>
    /// The opt-in performance report: a minute of frames in a park, said in a few log lines a player can send. It names what is
    /// needed to tell the causes apart: how slow, whether Tyrant's own code is the reason, and whether graphics memory is full.
    /// </summary>
    public sealed class PerformanceReport
    {
        public const double Interval = 60, SlowFrameMs = 100;

        private static readonly string[] Names = { "regular checks", "rig edits", "textures and models put on animals", "looks", "sounds" };

        private readonly double[] _own = new double[CostMeter.Parts];
        private readonly double[] _times = new double[3];
        private readonly int[] _timed = new int[3];
        private double _seconds, _worstMs, _worstOwnMs;
        private int _frames, _slow;

        public bool Due => _seconds >= Interval;

        /// <param name="seconds">How long the frame took.</param>
        /// <param name="ownMs">Tyrant's own time in it, per <see cref="CostPart"/>.</param>
        public void AddFrame(double seconds, double[] ownMs, FrameTimes times = default)
        {
            AddTime(0, times.Main);
            AddTime(1, times.Render);
            AddTime(2, times.Card);
            var (ms, own) = (seconds * 1000, 0.0);
            for (var i = 0; i < _own.Length; i++)
            {
                _own[i] += ownMs[i];
                own += ownMs[i];
            }
            _seconds += seconds;
            _frames++;
            if (ms > SlowFrameMs) _slow++;
            if (ms <= _worstMs) return;
            _worstMs = ms;
            _worstOwnMs = own;
        }

        private void AddTime(int of, double ms)
        {
            if (ms <= 0) return;
            _times[of] += ms;
            _timed[of]++;
        }

        private string Time(int of) => _timed[of] == 0 ? "unknown" : Say($"{_times[of] / _timed[of]:0.0} ms");

        public void Restart()
        {
            Array.Clear(_times, 0, _times.Length);
            Array.Clear(_timed, 0, _timed.Length);
            Array.Clear(_own, 0, _own.Length);
            _seconds = _worstMs = _worstOwnMs = 0;
            _frames = _slow = 0;
        }

        public IReadOnlyList<string> Lines(PerformanceNumbers n)
        {
            if (_frames == 0) return Array.Empty<string>();
            var parts = _own.Select((ms, i) => (Name: Names[i], Ms: ms / _frames)).Where(p => p.Ms >= 0.005).OrderByDescending(p => p.Ms)
                .Select(p => Say($"{p.Name} {p.Ms:0.00}")).ToList();
            var mods = (n.AllTextureBytes is { } all ? Say($"all textures {all >> 20} MB, ") : "") + Say($"mod textures {n.ModTextureBytes >> 20} MB ({n.ModTextures})");
            var memory = n.GameBytes is { } used && n.AllowedBytes is { } allowed
                ? Say($"the game uses {used >> 20} MB of the {allowed >> 20} MB Windows allows it (card: {n.CardMb} MB), {mods}.")
                    + (used > allowed ? " TOO MUCH: the card's memory is full, which makes the game slow." : "")
                : Say($"the game's use is unknown (card: {n.CardMb} MB), {mods}.");
            var drawn = n.DrawCalls is { } calls && n.Triangles is { } triangles ? Say($"; {calls} draw calls, {triangles / 1e6:0.0} million triangles") : "";
            var waiting = _timed[0] == 0 ? "" : Say($" (and {Math.Max(0, _seconds * 1000 / _frames - _times[0] / _timed[0]):0.0} ms waiting)");
            var card = _timed[2] == 0 ? Time(2) : $"at most {Time(2)} (waiting can be in it)";
            var lines = new List<string>
            {
                Say($"Performance over {_seconds:0} s: {_frames / _seconds:0} FPS, worst frame {_worstMs:0} ms ({_worstOwnMs:0} ms of it Tyrant's), {_slow} {(_slow == 1 ? "frame" : "frames")} over {SlowFrameMs:0} ms."),
                Say($"  Tyrant's own code: {_own.Sum() / _frames:0.00} ms of each {_seconds * 1000 / _frames:0.0} ms frame{(parts.Count == 0 ? "" : " (" + string.Join(", ", parts) + ")")}."),
                $"  Per frame: main thread {Time(0)}{waiting}, render thread {Time(1)}, graphics card {card}{drawn}{Limit(n)}.",
                "  Graphics memory: " + memory,
                n.Animals is { } animals
                    ? Say($"  Animals: {animals}, of which {n.ModSpeciesAnimals} of mod species ({n.ModSpecies} species) and {n.ModSkinAnimals} with a mod skin.")
                    : "  Animals: unknown.",
            };
            if (n.Rigs != null) lines.AddRange(n.Rigs.Lines());
            return lines;
        }

        private static string Limit(PerformanceNumbers n)
        {
            if (!(n.VerticalSync is { } sync)) return "";
            var limit = sync > 0 ? "vertical sync" + (n.ScreenHz > 0 ? Say($" at {n.ScreenHz / sync:0} a second") : "")
                : n.FrameLimit > 0 ? Say($"{n.FrameLimit} a second") : "none";
            return "; frame limit: " + limit;
        }

        /// <summary>Written the same in every language, so reports can be compared.</summary>
        private static string Say(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
