using System;
using System.Threading;

namespace Tyrant.Framework.Core
{
    /// <summary>What Tyrant's own code does while the game runs, as the performance report splits it.</summary>
    public enum CostPart
    {
        /// <summary>The checks of every module, once a frame.</summary>
        Update,

        /// <summary>Rig edits, on every edited bone, every frame.</summary>
        Rigs,

        /// <summary>Textures and models put on an animal when the game sets it up; loading them from disk is in it.</summary>
        Animals,

        /// <summary>Looks: materials, iridescence and fur as animals grow or change.</summary>
        Looks,

        /// <summary>Sound replacements, on every sound the game starts.</summary>
        Sounds,
    }

    /// <summary>
    /// Times Tyrant's own code per frame. A part entered inside another is counted for the inner one only, so the parts add up.
    /// Off (the default) it does nothing at all. Only the thread that made it is timed (the game's main one).
    /// </summary>
    public sealed class CostMeter
    {
        public static readonly int Parts = Enum.GetValues(typeof(CostPart)).Length;

        private readonly Func<long> _clock;
        private readonly double _msPerTick;
        private readonly long[] _ticks = new long[Parts];
        private readonly double[] _frame = new double[Parts];
        private CostPart[] _open = new CostPart[8];
        private readonly Thread _thread = Thread.CurrentThread;
        private int _depth;
        private long _since;

        public CostMeter(Func<long> clock, long ticksPerSecond)
        {
            _clock = clock;
            _msPerTick = 1000.0 / ticksPerSecond;
        }

        public bool On { get; set; }

        /// <summary>Always followed by <see cref="Leave"/>, in a finally block.</summary>
        public void Enter(CostPart part)
        {
            if (!On || Thread.CurrentThread != _thread) return;
            var now = _clock();
            if (_depth > 0) _ticks[(int)_open[_depth - 1]] += now - _since;
            if (_depth == _open.Length) Array.Resize(ref _open, _depth * 2);
            _open[_depth++] = part;
            _since = now;
        }

        public void Leave()
        {
            if (!On || _depth == 0 || Thread.CurrentThread != _thread) return;
            var now = _clock();
            _ticks[(int)_open[--_depth]] += now - _since;
            _since = now;
        }

        /// <summary>Milliseconds per <see cref="CostPart"/> since the last call; the array is reused by the next one.</summary>
        public double[] TakeFrame()
        {
            for (var i = 0; i < Parts; i++)
            {
                _frame[i] = _ticks[i] * _msPerTick;
                _ticks[i] = 0;
            }
            return _frame;
        }
    }
}
