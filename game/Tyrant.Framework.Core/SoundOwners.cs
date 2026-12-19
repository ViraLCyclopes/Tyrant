using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>One entry of the game's AudioManager.AnimalAudioEvents queue, as the sound hook reads it.</summary>
    public readonly record struct SoundQueueEntry(bool Playing, IntPtr Instance, string? Path);

    /// <summary>Which queued animal sound a new FMOD instance belongs to (so a species' or skin's own replacement applies).</summary>
    public static class SoundOwners
    {
        /// <summary>
        /// The index of the entry the new instance belongs to, or -1. The December 2026 game creates the instance straight into the
        /// entry (getEvent(…).createInstance(out entry.eventInst)) before it plays: the entry already holds it. Older games
        /// created it through RuntimeManager.CreateInstance and stored it afterwards: then it is the playing entry of that event
        /// that has no instance yet.
        /// </summary>
        public static int Match(IReadOnlyList<SoundQueueEntry> queue, IntPtr instance, string path)
        {
            if (instance != IntPtr.Zero)
                for (var i = 0; i < queue.Count; i++)
                    if (queue[i].Instance == instance) return i;
            for (var i = 0; i < queue.Count; i++)
                if (queue[i].Playing && queue[i].Instance == IntPtr.Zero && string.Equals(queue[i].Path, path, StringComparison.OrdinalIgnoreCase))
                    return i;
            return -1;
        }
    }
}
