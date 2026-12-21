using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class TriangleOrderTests
{
    /// <summary>A flat grid's triangles, shuffled: the worst order a model can come in.</summary>
    private static int[] Shuffled(int side, int seed = 1)
    {
        var triangles = new List<int[]>();
        for (var y = 0; y < side - 1; y++)
            for (var x = 0; x < side - 1; x++)
            {
                var v = y * side + x;
                triangles.Add([v, v + 1, v + side]);
                triangles.Add([v + 1, v + side + 1, v + side]);
            }
        var random = new Random(seed);
        return triangles.OrderBy(_ => random.Next()).SelectMany(t => t).ToArray();
    }

    /// <summary>Each triangle with its winding, whichever corner it starts from.</summary>
    private static List<string> Triangles(int[] indices, int start, int count)
    {
        var result = new List<string>();
        for (var i = start; i < start + count; i += 3)
        {
            var (a, b, c) = (indices[i], indices[i + 1], indices[i + 2]);
            result.Add(new[] { $"{a},{b},{c}", $"{b},{c},{a}", $"{c},{a},{b}" }.Min(StringComparer.Ordinal)!);
        }
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static TMesh Mesh(int vertices, int[] indices, params (int Start, int Count)[] parts) => new()
    {
        VertexCount = vertices, Indices = indices,
        SubMeshStarts = parts.Select(p => p.Start).ToArray(), SubMeshCounts = parts.Select(p => p.Count).ToArray(),
    };

    [Fact]
    public void A_shuffled_model_is_reordered_with_the_same_triangles()
    {
        var before = Shuffled(60);
        var mesh = Mesh(3600, (int[])before.Clone(), (0, before.Length));
        Assert.True(TriangleOrder.MissesPerTriangle(before, 0, before.Length, 3600) > 2.5);

        Assert.True(TriangleOrder.Improve(mesh));

        Assert.True(TriangleOrder.MissesPerTriangle(mesh.Indices, 0, before.Length, 3600) < 0.85);
        Assert.Equal(Triangles(before, 0, before.Length), Triangles(mesh.Indices, 0, before.Length));
    }

    [Fact]
    public void Every_part_keeps_its_own_triangles()
    {
        var one = Shuffled(20);
        var two = Shuffled(20, 2);
        var before = one.Concat(two).ToArray();
        var mesh = Mesh(400, (int[])before.Clone(), (0, one.Length), (one.Length, two.Length));

        Assert.True(TriangleOrder.Improve(mesh));

        Assert.Equal(Triangles(before, 0, one.Length), Triangles(mesh.Indices, 0, one.Length));
        Assert.Equal(Triangles(before, one.Length, two.Length), Triangles(mesh.Indices, one.Length, two.Length));
    }

    [Fact]
    public void A_model_in_a_good_order_is_left_alone()
    {
        var mesh = Mesh(3600, Shuffled(60), (0, 59 * 59 * 6));
        TriangleOrder.Improve(mesh);
        var good = (int[])mesh.Indices.Clone();

        Assert.False(TriangleOrder.Improve(mesh));
        Assert.Equal(good, mesh.Indices);
    }

    [Fact]
    public void Degenerate_triangles_and_loose_vertices_survive()
    {
        var before = Shuffled(20).Concat(new[] { 5, 5, 6, 7, 7, 7 }).ToArray();
        var mesh = Mesh(500, (int[])before.Clone(), (0, before.Length)); // vertices 400 to 499 are unused

        Assert.True(TriangleOrder.Improve(mesh));
        Assert.Equal(Triangles(before, 0, before.Length), Triangles(mesh.Indices, 0, before.Length));
    }

    [Theory]
    [InlineData(0, 0)] // an empty part
    [InlineData(0, 1000)] // not whole triangles
    public void A_part_that_cannot_be_reordered_is_left_alone(int start, int count)
    {
        var before = Shuffled(20);
        var mesh = Mesh(400, (int[])before.Clone(), (start, count));

        Assert.False(TriangleOrder.Improve(mesh));
        Assert.Equal(before, mesh.Indices);
    }

    [Fact]
    public void Parts_that_share_indices_are_left_alone()
    {
        var before = Shuffled(20);
        var mesh = Mesh(400, (int[])before.Clone(), (0, before.Length), (300, 600));

        Assert.False(TriangleOrder.Improve(mesh));
        Assert.Equal(before, mesh.Indices);
    }
}
