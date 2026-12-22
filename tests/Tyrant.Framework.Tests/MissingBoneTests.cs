using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class MissingBoneTests
{
    /// <summary>Stands for the game's bone tree: a handle that says whether the tree behind it still exists.</summary>
    private sealed class Tree
    {
        public bool IsCreated { get; set; } = true;
    }

    private static readonly Func<object, bool> Exists = tree => ((Tree)tree).IsCreated;

    [Fact]
    public void A_bone_never_looked_for_is_not_known_to_be_missing()
    {
        Assert.False(new MissingBone().StillMissing(Exists));
    }

    [Fact]
    public void A_bone_the_tree_does_not_have_stays_missing_while_that_tree_exists()
    {
        // The search costs about a microsecond and leaves garbage; it ran every frame for every animal (HeadIK is in most edits).
        var bone = new MissingBone();
        bone.NotIn(new Tree());

        for (var frame = 0; frame < 1000; frame++) Assert.True(bone.StillMissing(Exists));
    }

    [Fact]
    public void A_new_tree_is_searched_again_at_once()
    {
        // A respawned animal gets a new tree, and that one may have the bone: its edit must not come late.
        var tree = new Tree();
        var bone = new MissingBone();
        bone.NotIn(tree);
        tree.IsCreated = false;

        Assert.False(bone.StillMissing(Exists));
    }

    [Fact]
    public void Missing_from_the_new_tree_as_well_is_remembered_for_the_new_tree()
    {
        var old = new Tree();
        var bone = new MissingBone();
        bone.NotIn(old);
        old.IsCreated = false;
        bone.NotIn(new Tree());

        Assert.True(bone.StillMissing(Exists));
    }

    [Fact]
    public void When_the_game_cannot_say_whether_a_tree_exists_the_bone_is_searched_every_time()
    {
        var bone = new MissingBone();
        bone.NotIn(new Tree());

        Assert.False(bone.StillMissing(null));
    }
}
