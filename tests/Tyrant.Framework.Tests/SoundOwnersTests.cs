using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class SoundOwnersTests
{
    static SoundQueueEntry E(bool playing, long instance, string? path) => new(playing, (IntPtr)instance, path);

    [Fact]
    public void The_entry_holding_the_new_instance_owns_it_even_when_not_playing()
    {
        // December 2026 game: getEvent(...).createInstance(out entry.eventInst) while the entry is not playing yet.
        var queue = new[] { E(true, 0, "event:/X/Call"), E(false, 55, "event:/X/Call") };
        Assert.Equal(1, SoundOwners.Match(queue, (IntPtr)55, "event:/X/Call"));
    }

    [Fact]
    public void Older_games_match_a_playing_entry_with_no_instance_yet_and_the_same_event()
    {
        // Before: RuntimeManager.CreateInstance(path) returned first, then the entry got it.
        var queue = new[] { E(true, 9, "event:/X/Call"), E(false, 0, "event:/X/Call"), E(true, 0, "event:/x/call") };
        Assert.Equal(2, SoundOwners.Match(queue, (IntPtr)77, "event:/X/Call"));
    }

    [Fact]
    public void No_owner_is_minus_one()
    {
        Assert.Equal(-1, SoundOwners.Match(new[] { E(true, 9, "event:/Other") }, (IntPtr)77, "event:/X/Call"));
        Assert.Equal(-1, SoundOwners.Match(Array.Empty<SoundQueueEntry>(), (IntPtr)77, "event:/X/Call"));
    }
}
