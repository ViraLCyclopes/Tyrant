using System;
using System.Collections.Generic;

namespace Tyrant.Framework.Core
{
    /// <summary>
    /// The order a model's triangles are drawn in. The graphics card remembers only the last few vertices: triangles that share
    /// vertices must follow each other, else the same vertex is worked out again and again, in every pass that draws the animal.
    /// Unity orders the models it imports; one that comes from Blender, or whose lower levels Tyrant made, is in any order (two
    /// to three vertices worked out per triangle, where 0.7 is possible). Only the order changes: the same triangles, facing the
    /// same way, of the same vertices.
    /// </summary>
    public static class TriangleOrder
    {
        /// <summary>The vertices remembered: a careful guess, real cards keep about this many or more.</summary>
        private const int Remembered = 16;

        /// <summary>A part above this many worked out vertices per triangle is worth reordering.</summary>
        private const double Poor = 1.0;

        /// <summary>Reorders every part whose order is poor; false when nothing changed.</summary>
        public static bool Improve(TMesh mesh)
        {
            if (SharesIndices(mesh)) return false;
            var changed = false;
            for (var s = 0; s < mesh.SubMeshStarts.Length; s++)
            {
                var (start, count) = (mesh.SubMeshStarts[s], mesh.SubMeshCounts[s]);
                if (count == 0 || count % 3 != 0) continue;
                var before = MissesPerTriangle(mesh.Indices, start, count, mesh.VertexCount);
                if (before <= Poor) continue;
                var ordered = Order(mesh.Indices, start, count, mesh.VertexCount);
                if (MissesPerTriangle(ordered, 0, count, mesh.VertexCount) >= before) continue;
                Array.Copy(ordered, 0, mesh.Indices, start, count);
                changed = true;
            }
            return changed;
        }

        /// <summary>How many vertices the card works out per triangle, when it remembers the last few: 3 at worst, about 0.6 at best.</summary>
        public static double MissesPerTriangle(int[] indices, int start, int count, int vertexCount)
        {
            if (count < 3) return 0;
            var entered = new int[vertexCount];
            var time = Remembered + 1;
            var misses = 0;
            for (var i = start; i < start + count; i++)
            {
                if (time - entered[indices[i]] <= Remembered) continue;
                entered[indices[i]] = time++;
                misses++;
            }
            return misses / (count / 3.0);
        }

        private static bool SharesIndices(TMesh mesh)
        {
            var parts = new List<(int Start, int Count)>();
            for (var s = 0; s < mesh.SubMeshStarts.Length; s++)
                if (mesh.SubMeshCounts[s] > 0) parts.Add((mesh.SubMeshStarts[s], mesh.SubMeshCounts[s]));
            parts.Sort((a, b) => a.Start.CompareTo(b.Start));
            for (var i = 1; i < parts.Count; i++)
                if (parts[i].Start < parts[i - 1].Start + parts[i - 1].Count) return true;
            return false;
        }

        /// <summary>
        /// Tipsify (Sander, Nehab and Barczak, "Fast Triangle Reordering for Vertex Locality and Reduced Overdraw", 2007): all
        /// triangles around one vertex, then around the remembered neighbour that will be forgotten soonest. Its time grows only
        /// with the number of triangles, so it can run while an animal loads.
        /// </summary>
        private static int[] Order(int[] indices, int start, int count, int vertexCount)
        {
            // The triangles around each vertex, in one array: those of v are around[first[v]] to around[first[v + 1] - 1].
            var first = new int[vertexCount + 1];
            for (var i = 0; i < count; i++) first[indices[start + i] + 1]++;
            for (var v = 0; v < vertexCount; v++) first[v + 1] += first[v];
            var around = new int[count];
            var fill = new int[vertexCount];
            var left = new int[vertexCount]; // the vertex's triangles still to be drawn
            for (var i = 0; i < count; i++)
            {
                var v = indices[start + i];
                around[first[v] + fill[v]++] = i / 3;
                left[v]++;
            }

            var result = new int[count];
            var written = 0;
            var drawn = new bool[count / 3];
            var entered = new int[vertexCount];
            var time = Remembered + 1;
            var recent = new int[count]; // a stack: where to go on when no neighbour has triangles left
            var recentCount = 0;
            var neighbours = new List<int>();
            var next = 0;
            var center = NextLeft();
            while (center >= 0)
            {
                neighbours.Clear();
                for (var a = first[center]; a < first[center + 1]; a++)
                {
                    var triangle = around[a];
                    if (drawn[triangle]) continue;
                    drawn[triangle] = true;
                    for (var corner = 0; corner < 3; corner++)
                    {
                        var v = indices[start + triangle * 3 + corner];
                        result[written++] = v;
                        recent[recentCount++] = v;
                        neighbours.Add(v);
                        left[v]--;
                        if (time - entered[v] > Remembered) entered[v] = time++;
                    }
                }
                center = Best();
            }
            return result;

            int Best()
            {
                var (best, oldest) = (-1, -1);
                foreach (var v in neighbours)
                {
                    if (left[v] == 0) continue;
                    var age = time - entered[v];
                    if (age + 2 * left[v] > Remembered) age = 0; // forgotten before its triangles are done
                    if (age > oldest) (best, oldest) = (v, age);
                }
                if (best >= 0) return best;
                while (recentCount > 0)
                {
                    var v = recent[--recentCount];
                    if (left[v] > 0) return v;
                }
                return NextLeft();
            }

            int NextLeft()
            {
                while (next < vertexCount && left[next] == 0) next++;
                return next < vertexCount ? next : -1;
            }
        }
    }
}
