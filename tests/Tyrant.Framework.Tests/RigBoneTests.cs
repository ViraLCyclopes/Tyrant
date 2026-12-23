using System.Numerics;
using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class RigBoneTests
{
    private static readonly RigQuaternion Turn = new RigQuaternion(0.1f, 0.2f, 0, 1).Normalized();
    private static readonly RigOffset Full = new() { Move = new RigVector3(0, 0.5f, 0), Rotate = Turn, Scale = new RigVector3(1.1f, 1.2f, 1.3f) };
    private static readonly RigOffset Moved = new() { Move = new RigVector3(0, 0.5f, 0), Rotate = RigQuaternion.Identity, Scale = RigVector3.One };
    private static readonly RigVector3 Rest = new(0, 1, 0);

    private static void Same(RigVector3 expected, RigVector3 actual) => Assert.InRange(RigVector3.Distance(expected, actual), 0, 1e-5f);

    [Fact]
    public void A_moved_bone_is_known_as_one_and_a_turned_one_is_not()
    {
        Assert.True(new RigBone(Moved).MoveOnly);
        Assert.False(new RigBone(Full).MoveOnly);
    }

    [Fact]
    public void Growth_that_left_the_bone_alone_gets_no_second_offset()
    {
        var bone = new RigBone(Moved);
        var p = Rest;
        Assert.True(bone.Animated(ref p)); // 1.5: what the game copies into its tree

        Assert.False(bone.GrownPosition(ref p));
        Same(new RigVector3(0, 1.5f, 0), p);
    }

    [Fact]
    public void Growth_that_put_the_position_back_gets_the_offset_on_its_value()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        var grown = new RigVector3(0.3f, 0.8f, -0.2f);
        var expected = Full.Move + Turn.Rotate(Full.Scale * grown);
        Assert.True(bone.GrownPosition(ref grown));
        Same(expected, grown);
    }

    [Fact]
    public void Growth_that_put_the_scale_back_gets_the_edits_scale_on_its_value()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        Assert.False(bone.GrownScale(ref s)); // still the composed scale
        var grown = new RigVector3(0.5f, 0.5f, 0.5f);
        Assert.True(bone.GrownScale(ref grown));
        Same(Full.Scale * new RigVector3(0.5f, 0.5f, 0.5f), grown);
    }

    [Fact]
    public void A_scale_that_only_lost_precision_in_the_games_matrix_is_not_a_grown_one()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        s.Y += 0.00005f;
        Assert.False(bone.GrownScale(ref s));
    }

    [Fact]
    public void The_animator_is_compared_with_what_the_bone_ended_the_last_frame_as()
    {
        var bone = new RigBone(Moved);
        var p = Rest;
        bone.Animated(ref p);
        var end = new RigVector3(0, 2.5f, 0); // growth and IK set it
        bone.Final(end);

        Assert.False(bone.Animated(ref end)); // an animal off screen: nothing wrote the bone
        // What the game copies into its tree this frame is that value, so growth is compared with it.
        Assert.False(bone.GrownPosition(ref end));
        Same(new RigVector3(0, 2.5f, 0), end);
    }

    [Fact]
    public void A_full_edit_on_a_bone_the_animator_skipped_is_not_written_again()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        Assert.True(bone.Animated(ref p, ref r, ref s));
        bone.Final(p, r, s);

        Assert.False(bone.Animated(ref p, ref r, ref s));
        Assert.False(bone.GrownScale(ref s));
    }

    // ---- directly in the game's memory: one 4x4 matrix per bone, a column after the other ----

    private static float[] Columns(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        // System.Numerics keeps the transposed matrix in rows, which are Unity's columns.
        var m = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        return [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];
    }

    private static unsafe float[] Grow(ref RigBone bone, float[] matrix)
    {
        var copy = (float[])matrix.Clone();
        fixed (float* m = copy)
        {
            bone.Matrix = (IntPtr)m;
            bone.Grow();
            bone.Matrix = IntPtr.Zero;
        }
        return copy;
    }

    private static void SameMatrix(float[] expected, float[] actual)
    {
        for (var i = 0; i < 16; i++) Assert.True(MathF.Abs(expected[i] - actual[i]) < 1e-5f, $"[{i}]: {expected[i]} expected, {actual[i]} found");
    }

    [Fact]
    public void In_the_games_matrix_position_and_scale_get_the_edit_and_the_rotation_stays()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        var turned = Quaternion.Normalize(new Quaternion(0.3f, -0.1f, 0.2f, 1));
        var grown = new RigVector3(0.3f, 0.8f, -0.2f);
        var at = Full.Move + Turn.Rotate(Full.Scale * grown);
        SameMatrix(Columns(new Vector3(at.X, at.Y, at.Z), turned, new Vector3(1.1f * 0.9f, 1.2f * 0.8f, 1.3f * 0.7f)),
            Grow(ref bone, Columns(new Vector3(0.3f, 0.8f, -0.2f), turned, new Vector3(0.9f, 0.8f, 0.7f))));
    }

    [Fact]
    public void A_matrix_growth_left_alone_is_not_touched()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        var matrix = Columns(new Vector3(p.X, p.Y, p.Z), new Quaternion(r.X, r.Y, r.Z, r.W), new Vector3(s.X, s.Y, s.Z));
        Assert.Equal(matrix, Grow(ref bone, matrix));
    }

    [Fact]
    public void A_mirrored_bone_growth_left_alone_is_not_scaled_twice()
    {
        // The game reads the scale of a mirrored matrix back as negative on all three axes, whichever axis is mirrored.
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, new RigVector3(-1, 1, 1));
        bone.Animated(ref p, ref r, ref s);

        var matrix = Columns(new Vector3(p.X, p.Y, p.Z), new Quaternion(r.X, r.Y, r.Z, r.W), new Vector3(s.X, s.Y, s.Z));
        Assert.Equal(matrix, Grow(ref bone, matrix));
        var asTheGameSaysIt = new RigVector3(-1.1f, -1.2f, -1.3f);
        Assert.False(bone.GrownScale(ref asTheGameSaysIt));
    }

    [Fact]
    public void A_moved_bones_matrix_only_gets_another_position()
    {
        var bone = new RigBone(Moved);
        var p = Rest;
        bone.Animated(ref p);

        var turned = Quaternion.Normalize(new Quaternion(0.3f, -0.1f, 0.2f, 1));
        SameMatrix(Columns(new Vector3(0, 0.7f, 0.1f), turned, new Vector3(0.5f, 0.6f, 0.7f)),
            Grow(ref bone, Columns(new Vector3(0, 0.2f, 0.1f), turned, new Vector3(0.5f, 0.6f, 0.7f))));
    }

    [Fact]
    public void A_bone_growth_shrank_to_nothing_stays_a_number()
    {
        var bone = new RigBone(Full);
        var (p, r, s) = (Rest, RigQuaternion.Identity, RigVector3.One);
        bone.Animated(ref p, ref r, ref s);

        Assert.All(Grow(ref bone, Columns(new Vector3(0, 1, 0), Quaternion.Identity, Vector3.Zero)), v => Assert.True(float.IsFinite(v)));
    }

    [Fact]
    public void A_bone_that_is_not_in_the_games_tree_is_left_alone()
    {
        new RigBone(Full).Grow(); // no matrix: must not touch memory
    }

    [Fact]
    public void It_is_plain_memory_so_that_the_games_other_threads_can_work_on_it()
    {
        Assert.False(System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<RigBone>());
    }
}
