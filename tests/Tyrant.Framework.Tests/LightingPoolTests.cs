using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class LightingPoolTests
{
    private sealed class Profile
    {
        public LightingValues Values = LightingValues.GameDefaults();
    }

    private static LightingValues With(float translucency) { var v = LightingValues.GameDefaults(); v.Translucency = translucency; return v; }

    private static (LightingPool<Profile> Pool, List<Profile> Created) NewPool()
    {
        var created = new List<Profile>();
        var pool = new LightingPool<Profile>(v => { var p = new Profile { Values = v.Copy() }; created.Add(p); return p; }, (p, v) => p.Values = v.Copy());
        return (pool, created);
    }

    [Fact]
    public void Shared_dedupes_equal_values()
    {
        var (pool, created) = NewPool();
        var a = pool.Shared(With(0.2f));
        var b = pool.Shared(With(0.2f));
        var c = pool.Shared(With(0.3f));
        Assert.Same(a, b);
        Assert.NotSame(a, c);
        Assert.Equal(2, pool.Count);
        Assert.Equal(2, created.Count);
    }

    [Fact]
    public void Fork_then_100_writes_keeps_count()
    {
        var (pool, created) = NewPool();
        pool.Shared(With(0.2f));
        var forked = pool.Fork(With(0.2f));
        Assert.Equal(2, pool.Count);
        for (var i = 0; i < 100; i++) pool.Write(forked, With(i / 100f));
        Assert.Equal(2, pool.Count);
        Assert.Equal(2, created.Count);
        Assert.Equal(0.99f, forked.Values.Translucency);
    }

    [Fact]
    public void Write_never_creates_and_rekeys()
    {
        var (pool, created) = NewPool();
        var a = pool.Shared(With(0.2f));
        pool.Write(a, With(0.5f));
        Assert.Single(created);
        Assert.Same(a, pool.Shared(With(0.5f))); // found under its new values
        Assert.Single(created);
        Assert.NotSame(a, pool.Shared(With(0.2f))); // the old values are free again
    }

    [Fact]
    public void Share_lets_a_saved_fork_serve_its_values()
    {
        var (pool, created) = NewPool();
        var forked = pool.Fork(With(0.4f));
        pool.Share(forked);
        Assert.Same(forked, pool.Shared(With(0.4f)));
        Assert.Single(created);
    }

    [Fact]
    public void Write_of_a_foreign_profile_throws()
    {
        var (pool, _) = NewPool();
        Assert.Throws<ArgumentException>(() => pool.Write(new Profile(), With(0.1f)));
    }
}
