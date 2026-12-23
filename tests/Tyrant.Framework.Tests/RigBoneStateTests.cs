using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class RigBoneStateTests
{
    private static readonly RigOffset Lift = new() { Move = new RigVector3(0, 0.5f, 0), Rotate = RigQuaternion.Identity, Scale = RigVector3.One };
    private static readonly RigVector3 Rest = new(0, 1, 0);

    private static RigQuaternion Turn(float angle) => new(0, MathF.Sin(angle / 2), 0, MathF.Cos(angle / 2));

    /// <summary>One frame: the animator's values go in, the composed values come out and end the frame as the bone's final pose.</summary>
    private static (RigVector3 P, RigQuaternion R, RigVector3 S) Frame(ref RigBoneState bone, RigVector3 p, RigQuaternion r, RigVector3 s)
    {
        bone.Compose(Lift, ref p, ref r, ref s);
        bone.NoteFinal(p, r, s);
        return (p, r, s);
    }

    [Fact]
    public void A_bone_whose_rotation_is_animated_but_position_never_rewritten_is_moved_once_not_every_frame()
    {
        // The Nursery preview: the animation turns the bone each frame; nothing resets its position, so the transform keeps
        // last frame's composed value. Stacking the move there sent the bone (and the mesh weighted to it) off into the sky.
        var bone = new RigBoneState();
        var (p, _, s) = Frame(ref bone, Rest, Turn(0.1f), RigVector3.One);
        for (var i = 2; i <= 60; i++) (p, _, s) = Frame(ref bone, p, Turn(0.1f * i), s);

        Assert.Equal(1.5f, p.Y, 5);
    }

    [Fact]
    public void A_bone_the_animator_rewrites_every_frame_gets_the_offset_on_the_new_value()
    {
        var bone = new RigBoneState();
        Frame(ref bone, Rest, Turn(0.1f), RigVector3.One);

        var (p, _, _) = Frame(ref bone, new RigVector3(0, 2, 0), Turn(0.2f), RigVector3.One);

        Assert.Equal(2.5f, p.Y, 5);
    }

    [Fact]
    public void A_bone_the_animator_skipped_keeps_its_pose_and_is_not_written()
    {
        var bone = new RigBoneState();
        var (p, r, s) = Frame(ref bone, Rest, Turn(0.1f), RigVector3.One);

        Assert.False(bone.Compose(Lift, ref p, ref r, ref s));
        Assert.Equal(1.5f, p.Y, 5);
    }

    [Fact]
    public void The_first_frame_composes_whatever_the_bone_holds()
    {
        var bone = new RigBoneState();
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);

        Assert.True(bone.Compose(Lift, ref p, ref r, ref s));
        Assert.Equal(1.5f, p.Y, 5);
    }

    private static float Degrees(float d) => d * MathF.PI / 180;

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(0.0033f, 1f)] // the most a real mod's export left on a bone that was only moved
    [InlineData(0f, 1.000005f)]
    public void A_moved_bone_with_rounding_noise_from_the_model_export_is_only_moved(float degrees, float scale)
    {
        var edit = Lift;
        edit.Rotate = Turn(Degrees(degrees));
        edit.Scale = new RigVector3(1, scale, 1);
        Assert.True(RigBoneState.IsTranslation(edit));

        // The same rotation, written the other way round.
        edit.Rotate = new RigQuaternion(-edit.Rotate.X, -edit.Rotate.Y, -edit.Rotate.Z, -edit.Rotate.W);
        Assert.True(RigBoneState.IsTranslation(edit));
    }

    [Theory]
    [InlineData(0.05f, 1f)]
    [InlineData(-0.05f, 1f)]
    [InlineData(180f, 1f)]
    [InlineData(0f, 1.001f)]
    [InlineData(0f, 0.999f)]
    public void A_small_turn_or_scale_someone_made_is_applied(float degrees, float scale)
    {
        var edit = Lift;
        edit.Rotate = Turn(Degrees(degrees));
        edit.Scale = new RigVector3(1, scale, 1);
        Assert.False(RigBoneState.IsTranslation(edit));
    }

    [Fact]
    public void Leaving_the_noise_out_moves_nothing_by_a_visible_amount()
    {
        // The largest turn that counts as noise, on a bone 10 m from its parent.
        var edit = Lift;
        edit.Rotate = Turn(Degrees(0.0099f));
        Assert.True(RigBoneState.IsTranslation(edit));
        var full = new RigVector3(10, 0, 0);
        var (r, s) = (RigQuaternion.Identity, RigVector3.One);
        edit.Apply(ref full, ref r, ref s);
        Assert.InRange(RigVector3.Distance(full, new RigVector3(10, 0, 0) + edit.Move), 0, 0.002f);
    }

    [Fact]
    public void A_translation_preserves_growth_writeback_and_only_moves_a_new_position()
    {
        var bone = new RigBoneState();
        var p = Rest;
        Assert.True(bone.ComposeTranslation(Lift.Move, ref p));
        Assert.Equal(1.5f, p.Y);
        p.Y = 2.5f; // growth and IK set the final position
        bone.NoteFinalPosition(p);
        for (var i = 0; i < 60; i++) Assert.False(bone.ComposeTranslation(Lift.Move, ref p));
        Assert.Equal(2.5f, p.Y);
        p.Y = 3;
        Assert.True(bone.ComposeTranslation(Lift.Move, ref p));
        Assert.Equal(3.5f, p.Y);
    }
}
