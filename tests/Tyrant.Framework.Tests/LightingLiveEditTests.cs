using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingLiveEditTests
{
    private sealed class Profile
    {
        public LightingValues Values = LightingValues.GameDefaults();
    }

    private static LightingValues With(float translucency) { var v = LightingValues.GameDefaults(); v.Translucency = translucency; return v; }

    [Fact]
    public void Discarding_an_edit_on_a_saved_shared_profile_puts_its_values_and_key_back()
    {
        var refreshed = new List<Profile>();
        var pool = new LightingPool<Profile>(v => new Profile { Values = v.Copy() }, (p, v) => p.Values = v.Copy());
        // After a save: the fork is shared under the saved values and the owner wears it.
        var fork = pool.Fork(With(0.4f));
        pool.Share(fork);
        var edit = new LightingLiveEdit<Profile>(pool, p => p.Values.Copy(), p => refreshed.Add(p));

        edit.Begin(fork);
        pool.Write(fork, With(0.9f)); // the unsaved edit
        edit.Discard();

        Assert.Equal(0.4f, fork.Values.Translucency);
        Assert.Same(fork, pool.Shared(With(0.4f))); // the saved values still find it: no new profile, no new slot
        Assert.Equal(1, pool.Count);
        Assert.Contains(fork, refreshed);
        Assert.False(edit.Active);
    }

    [Fact]
    public void Keeping_an_edit_leaves_the_new_values()
    {
        var pool = new LightingPool<Profile>(v => new Profile { Values = v.Copy() }, (p, v) => p.Values = v.Copy());
        var fork = pool.Fork(With(0.4f));
        var edit = new LightingLiveEdit<Profile>(pool, p => p.Values.Copy(), _ => { });
        edit.Begin(fork);
        pool.Write(fork, With(0.9f));
        edit.Keep();
        edit.Discard(); // nothing to discard any more
        Assert.Equal(0.9f, fork.Values.Translucency);
    }
}
