using System.Reflection;
using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class CompiledAccessTests
{
    /// <summary>Like the game's float3: a struct of three public fields with a three-number constructor.</summary>
    public struct Float3
    {
        public float x, y, z;

        public Float3(float x, float y, float z) => (this.x, this.y, this.z) = (x, y, z);
    }

    /// <summary>Like the game's VirtualValueTransform: a struct that is only a handle; its values live elsewhere.</summary>
    public struct Handle
    {
        public static readonly Dictionary<int, Float3> Store = [];
        private readonly int _id;

        public Handle(int id) => _id = id;

        public Float3 localPosition
        {
            get => Store[_id];
            set => Store[_id] = value;
        }

        public bool IsCreated => _id != 0;
        public int TransformID => _id * 10;
    }

    public sealed class Holder
    {
        public Float3 Value { get; set; }
        public int Number => 7;
    }

    private static PropertyInfo Property<T>(string name) => typeof(T).GetProperty(name)!;
    private static FieldInfo Field(string name) => typeof(Float3).GetField(name)!;

    [Fact]
    public void A_struct_handles_vector_is_read_and_written_through_its_box()
    {
        object boxed = new Handle(3);
        Handle.Store[3] = new Float3(1, 2, 3);
        var read = CompiledAccess.VectorReader(Property<Handle>("localPosition"), Field("x"), Field("y"), Field("z"));
        var write = CompiledAccess.VectorWriter(Property<Handle>("localPosition"));

        read(boxed, out var x, out var y, out var z);
        Assert.Equal((1f, 2f, 3f), (x, y, z));

        write(boxed, 4, 5, 6);
        Assert.Equal((4f, 5f, 6f), (Handle.Store[3].x, Handle.Store[3].y, Handle.Store[3].z));
    }

    [Fact]
    public void Plain_values_of_a_struct_are_read()
    {
        Assert.True(CompiledAccess.Getter<bool>(Property<Handle>("IsCreated"))(new Handle(2)));
        Assert.False(CompiledAccess.Getter<bool>(Property<Handle>("IsCreated"))(new Handle(0)));
        Assert.Equal(20, CompiledAccess.Getter<int>(Property<Handle>("TransformID"))(new Handle(2)));
    }

    [Fact]
    public void A_class_works_the_same_way()
    {
        var holder = new Holder { Value = new Float3(1, 2, 3) };
        var read = CompiledAccess.VectorReader(Property<Holder>("Value"), Field("x"), Field("y"), Field("z"));

        CompiledAccess.VectorWriter(Property<Holder>("Value"))(holder, 7, 8, 9);
        read(holder, out var x, out var y, out var z);

        Assert.Equal((7f, 8f, 9f), (x, y, z));
        Assert.Equal(7, CompiledAccess.Getter<int>(Property<Holder>("Number"))(holder));
    }

    [Fact]
    public void A_vector_without_a_three_number_constructor_is_refused()
    {
        Assert.Throws<MissingMethodException>(() => CompiledAccess.VectorWriter(typeof(string).GetProperty("Length")!));
    }

    /// <summary>Like the game's bone tree: scale is kept as the lengths of a turned matrix's axes, so it comes back rounded.</summary>
    public struct MatrixBone
    {
        public static System.Numerics.Matrix4x4 Matrix = System.Numerics.Matrix4x4.CreateFromYawPitchRoll(0.7f, 0.3f, 1.1f);

        public Float3 localScale
        {
            get => new(Row(0).Length(), Row(1).Length(), Row(2).Length());
            set
            {
                var turn = System.Numerics.Matrix4x4.CreateFromYawPitchRoll(0.7f, 0.3f, 1.1f);
                Matrix = System.Numerics.Matrix4x4.CreateScale(value.x, value.y, value.z) * turn;
            }
        }

        private static System.Numerics.Vector3 Row(int i) => new(Matrix[i, 0], Matrix[i, 1], Matrix[i, 2]);
    }

    [Fact]
    public void A_scale_written_to_the_bone_tree_counts_as_landed_though_it_comes_back_rounded()
    {
        // An exact compare said "a compiled write did not land" and rig edits went the slow way for the whole session.
        object bone = new MatrixBone();
        var read = CompiledAccess.VectorReader(Property<MatrixBone>("localScale"), Field("x"), Field("y"), Field("z"));
        var write = CompiledAccess.VectorWriter(Property<MatrixBone>("localScale"));
        var rounded = 0;
        for (var i = 1; i <= 200; i++)
        {
            var scale = new RigVector3(0.05f * i, 1.067f, 0.97f * 1.1f);
            write(bone, scale.X, scale.Y, scale.Z);
            read(bone, out var x, out var y, out var z);
            var back = new RigVector3(x, y, z);
            if (back != scale) rounded++;
            Assert.True(CompiledAccess.Landed(scale, back), $"{scale} came back as {back}");
        }
        Assert.True(rounded > 0); // otherwise this test shows nothing
    }

    [Fact]
    public void A_write_that_changed_nothing_or_gave_no_number_has_not_landed()
    {
        Assert.False(CompiledAccess.Landed(new RigVector3(1.1f, 1.1f, 1.1f), RigVector3.One));
        Assert.False(CompiledAccess.Landed(new RigVector3(0, 0.23f, 0.05f), new RigVector3(0, 0.2f, 0.05f)));
        Assert.False(CompiledAccess.Landed(RigVector3.One, new RigVector3(1, float.NaN, 1)));
        Assert.True(CompiledAccess.Landed(new RigVector3(0, 0.23f, -0.05f), new RigVector3(0, 0.23f, -0.05f)));
    }
}
