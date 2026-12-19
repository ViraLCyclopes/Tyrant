using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// Tyrant's lighting profiles. The game gives a profile a slot the first time it is shown and never frees it during a run,
    /// so profiles are made as rarely as possible: owners with equal values share one (<see cref="Shared"/>), and live editing
    /// changes one forked profile in place (<see cref="Write"/>) instead of making a new one per slider move.
    /// </summary>
    public sealed class LightingPool<TProfile> where TProfile : class
    {
        private readonly Func<LightingValues, TProfile> _create;
        private readonly Action<TProfile, LightingValues> _write;
        private readonly Dictionary<string, TProfile> _shared = new Dictionary<string, TProfile>(StringComparer.Ordinal);
        private readonly Dictionary<TProfile, string> _keys = new Dictionary<TProfile, string>(ReferenceEqualityComparer<TProfile>.Instance);

        public LightingPool(Func<LightingValues, TProfile> create, Action<TProfile, LightingValues> write)
        {
            _create = create;
            _write = write;
        }

        /// <summary>Every profile made so far (shared and forked).</summary>
        public int Count => _keys.Count;

        /// <summary>The one profile for these values; made at most once per set of values.</summary>
        public TProfile Shared(LightingValues values)
        {
            var key = values.Key();
            if (_shared.TryGetValue(key, out var found)) return found;
            var profile = _create(values.Copy());
            _shared[key] = profile;
            _keys[profile] = key;
            return profile;
        }

        /// <summary>A new profile of its own, for live editing; other owners never get it until <see cref="Share"/>.</summary>
        public TProfile Fork(LightingValues values)
        {
            var profile = _create(values.Copy());
            _keys[profile] = values.Key();
            return profile;
        }

        /// <summary>Changes a profile this pool made; never makes one. A shared profile moves to its new values' key.</summary>
        public void Write(TProfile profile, LightingValues values)
        {
            if (!_keys.TryGetValue(profile, out var old)) throw new ArgumentException("This profile was not made by this pool.", nameof(profile));
            _write(profile, values.Copy());
            var key = values.Key();
            _keys[profile] = key;
            if (_shared.TryGetValue(old, out var shared) && ReferenceEquals(shared, profile))
            {
                _shared.Remove(old);
                if (!_shared.ContainsKey(key)) _shared[key] = profile;
            }
        }

        /// <summary>A forked profile (e.g. after its look was saved) now serves its values to other owners, when no profile does yet.</summary>
        public void Share(TProfile profile)
        {
            if (!_keys.TryGetValue(profile, out var key)) throw new ArgumentException("This profile was not made by this pool.", nameof(profile));
            if (!_shared.ContainsKey(key)) _shared[key] = profile;
        }

        private sealed class ReferenceEqualityComparer<T> : IEqualityComparer<T> where T : class
        {
            public static readonly ReferenceEqualityComparer<T> Instance = new ReferenceEqualityComparer<T>();
            public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
            public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
