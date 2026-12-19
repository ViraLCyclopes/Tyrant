using System;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// One live lighting edit on a profile from a <see cref="LightingPool{TProfile}"/>: it remembers the profile's values before
    /// the edit, so discarding writes them back. After a save the edited profile may be the one the owner wears (shared under
    /// the saved values): discarding then restores both its values and its key, so no profile is made and no slot is taken.
    /// </summary>
    public sealed class LightingLiveEdit<TProfile> where TProfile : class
    {
        private readonly LightingPool<TProfile> _pool;
        private readonly Func<TProfile, LightingValues> _read;
        private readonly Action<TProfile> _refresh;
        private TProfile? _profile;
        private LightingValues? _before;

        /// <param name="read">The profile's values now.</param>
        /// <param name="refresh">Puts a profile's changed values into the game's table.</param>
        public LightingLiveEdit(LightingPool<TProfile> pool, Func<TProfile, LightingValues> read, Action<TProfile> refresh)
        {
            _pool = pool;
            _read = read;
            _refresh = refresh;
        }

        public bool Active => _profile != null;

        public TProfile? Profile => _profile;

        /// <summary>Starts editing this profile (a running edit of another one is discarded first).</summary>
        public void Begin(TProfile profile)
        {
            if (ReferenceEquals(profile, _profile)) return;
            Discard();
            _profile = profile;
            _before = _read(profile);
        }

        /// <summary>The profile gets its values from before the edit back.</summary>
        public void Discard()
        {
            if (_profile == null) return;
            var profile = _profile;
            _pool.Write(profile, _before!);
            _refresh(profile);
            _profile = null;
            _before = null;
        }

        /// <summary>The edit was saved: its values stay.</summary>
        public void Keep()
        {
            _profile = null;
            _before = null;
        }
    }
}
