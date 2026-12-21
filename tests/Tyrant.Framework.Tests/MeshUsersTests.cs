using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class MeshUsersTests
{
    [Fact]
    public void A_skin_change_does_not_free_a_mesh_used_by_another_renderer()
    {
        var assigned = new HashSet<string> { "park" };
        var users = new MeshUsers<string>(r => !assigned.Contains(r));
        users.Track("preview");
        users.Track("park");
        Assert.False(users.Expired(0));
        Assert.False(users.Expired(500));
        assigned.Clear();
        Assert.False(users.Expired(501));
        Assert.True(users.Expired(561));
    }

    [Fact]
    public void Reuse_between_sweeps_resets_the_grace_period()
    {
        var users = new MeshUsers<string>(_ => true);
        Assert.False(users.Expired(0));
        users.Track("preview");
        users.Track("preview");
        Assert.False(users.Expired(65));
        Assert.False(users.Expired(124));
        Assert.True(users.Expired(125));
    }
}
