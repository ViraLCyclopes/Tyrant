using System;
using System.Collections.Generic;
using System.Linq;

namespace Tyrant.Framework.Core
{
    /// <summary>Where rig edits hook into the game's animal pipeline (PrehistoricKingdom.IK.PKSolverScheduler).</summary>
    public static class RigHooks
    {
        /// <summary>
        /// The scheduler method whose prefix runs after the animator wrote the bones and before the game copies them into its job
        /// tree (StartUpdateVirtualTransformsJobs(syncToVirtual: true)): the December 2026 game copies in OnBeginLateUpdate
        /// (LateUpdate −1002); older games copy inside OnBeforeLateUpdate (−1000). Null when the scheduler has neither.
        /// An edit made after the copy reaches the job tree only through the growth step, which carries position and scale but
        /// not rotation: the write-back then loses every rotation edit.
        /// </summary>
        public static string? BeforeCopy(IEnumerable<string> schedulerMethods)
        {
            var names = new HashSet<string>(schedulerMethods, StringComparer.Ordinal);
            return names.Contains("OnBeginLateUpdate") ? "OnBeginLateUpdate" : names.Contains("OnBeforeLateUpdate") ? "OnBeforeLateUpdate" : null;
        }
    }
}
