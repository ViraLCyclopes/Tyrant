using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>One shared model can be assigned to several animals and LODs, including inactive renderers.</summary>
    public sealed class MeshUsers<T> where T : class
    {
        private readonly HashSet<T> _users = new HashSet<T>();
        private readonly Predicate<T> _detached;
        private double? _unusedSince;

        public MeshUsers(Predicate<T> detached) => _detached = detached;

        public void Track(T renderer)
        {
            _users.Add(renderer);
            _unusedSince = null;
        }

        /// <summary>Wait a minute after the last renderer disappears or changes mesh, even after a partial build.</summary>
        public bool Expired(double now)
        {
            _users.RemoveWhere(_detached);
            if (_users.Count > 0) return false;
            _unusedSince ??= now;
            return now - _unusedSince.Value >= 60;
        }
    }
}
