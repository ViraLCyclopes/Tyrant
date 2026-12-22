using System;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// An edited bone the game's bone tree does not have (HeadIK, eyelids, fingers…). The game fills a tree once, when it makes
    /// it, so the answer holds for as long as that tree exists. Without this the bone was searched for by reflection every
    /// frame for every animal, which was most of what such an edit cost and left garbage each time.
    /// </summary>
    public sealed class MissingBone
    {
        private object? _tree;

        /// <summary>The bone was searched for in this tree and is not in it.</summary>
        public void NotIn(object tree) => _tree = tree;

        /// <summary>
        /// True while the tree last searched still exists. A respawned animal gets a new tree, which must be searched at once.
        /// <paramref name="exists"/> null (the game no longer says): never, so the bone is searched for every time.
        /// </summary>
        public bool StillMissing(Func<object, bool>? exists) => _tree != null && exists != null && exists(_tree);
    }
}
