using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Tyrant.Framework.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Tyrant.Framework
{
    /// <summary>
    /// Gives animals the models and rig edits mods set: the skin's entry, else the species'. Each LOD renderer gets the
    /// matching .tmesh as its sharedMesh; bones, materials and the game's growth shape keys stay, and the bind poses are the
    /// original mesh's unless the .tmesh brings its own (a model made for a rig edit). A rig edit without a model keeps the
    /// game's mesh. A model that cannot be loaded is logged once and the animal keeps its own.
    /// </summary>
    internal static class ModelModule
    {
        private static ModelTable _table = ModelTable.Build(Array.Empty<LoadedMod>());
        private static readonly Dictionary<string, Mesh?> Built = new Dictionary<string, Mesh?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Meshes this module put on renderers (by instance id): the .tmesh each came from and the game mesh it replaced.</summary>
        private sealed class ReplacementMesh
        {
            public readonly string Key;
            public readonly Mesh Original;
            public readonly Mesh BuiltMesh;
            public readonly MeshUsers<SkinnedMeshRenderer> Users;

            public ReplacementMesh(string key, Mesh original, Mesh built)
            {
                (Key, Original, BuiltMesh) = (key, original, built);
                Users = new MeshUsers<SkinnedMeshRenderer>(renderer => renderer == null || renderer.sharedMesh != built);
            }
        }

        private static readonly Dictionary<int, ReplacementMesh> Ours = new Dictionary<int, ReplacementMesh>();
        private static readonly List<int> Expired = new List<int>();
        private static float _nextSweep;
        private static readonly HashSet<string> Announced = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<Type, PropertyInfo?> BaseDataProperty = new Dictionary<Type, PropertyInfo?>();

        public static bool HasModels => _table.Count > 0;

        public static void Start(IReadOnlyList<LoadedMod> mods)
        {
            _table = ModelTable.Build(mods, out var messages);
            foreach (var message in messages) FrameworkMod.Log.Warning(message);
        }

        public static void Apply(object animal, IReadOnlyList<Renderer> lods, string? skinKey)
        {
            if (!HasModels || lods.Count == 0) return;
            if (!_table.TryChoose(SpeciesOf(animal), skinKey, out var set))
            {
                RestoreOriginals(lods); // e.g. the animal changed to a skin without a model of its own
                RigModule.Set(animal, null);
                return;
            }
            RigModule.Set(animal, set.Rig);
            if (set.LodPaths.Count == 0)
            {
                RestoreOriginals(lods); // a rig edit on the game's own mesh
                if (Announced.Add(set.ModId + "|" + set.Target + "|rig|" + skinKey))
                    FrameworkMod.Log.Msg($"Rig edit on {set.Target} ({set.ModId}{(skinKey == null ? "" : ", skin " + skinKey)}).");
                return;
            }
            var meshes = new Mesh?[lods.Count];
            for (var i = 0; i < lods.Count; i++)
            {
                if (!(lods[i] is SkinnedMeshRenderer renderer) || renderer.sharedMesh == null) continue;
                var original = OriginalOf(renderer.sharedMesh);
                meshes[i] = MeshFor(set.LodPaths[Math.Min(i, set.LodPaths.Count - 1)], original, set.ModId);
                if (meshes[i] == null)
                {
                    RestoreOriginals(lods); // logged once; the animal keeps its own model on every LOD
                    return;
                }
            }
            for (var i = 0; i < lods.Count; i++)
            {
                var mesh = meshes[i];
                if (mesh == null || !(lods[i] is SkinnedMeshRenderer renderer)) continue;
                Ours[mesh.GetInstanceID()].Users.Track(renderer);
                if (!ReferenceEquals(renderer.sharedMesh, mesh)) renderer.sharedMesh = mesh;
            }
            if (Announced.Add(set.ModId + "|" + set.Target + "|" + skinKey))
                FrameworkMod.Log.Msg($"Replaced {set.Target}'s model ({set.ModId}{(skinKey == null ? "" : ", skin " + skinKey)}).");
        }

        // A preview may disappear without another Apply. Check only renderers that received our meshes.
        public static void Tick()
        {
            if (Ours.Count == 0 || Time.realtimeSinceStartup < _nextSweep) return;
            var now = Time.realtimeSinceStartup;
            _nextSweep = now + 5f;
            try
            {
                Expired.Clear();
                foreach (var pair in Ours)
                {
                    var entry = pair.Value;
                    if (entry.BuiltMesh == null || entry.Users.Expired(now)) Expired.Add(pair.Key);
                }
                foreach (var id in Expired)
                {
                    var entry = Ours[id];
                    Ours.Remove(id);
                    Built.Remove(entry.Key);
                    if (entry.BuiltMesh != null) UnityEngine.Object.Destroy(entry.BuiltMesh);
                }
                if (Expired.Count > 0 && SpeciesMaterialDiagnostics.Enabled)
                    FrameworkMod.Log.Msg($"Released {Expired.Count} unused mod meshes, {Ours.Count} still cached.");
            }
            catch (Exception ex)
            {
                FrameworkMod.Log.Warning("Unused mod meshes could not be freed this time: " + ex.Message);
            }
        }

        private static Mesh OriginalOf(Mesh current) => Ours.TryGetValue(current.GetInstanceID(), out var ours) ? ours.Original : current;

        private static void RestoreOriginals(IReadOnlyList<Renderer> lods)
        {
            if (Ours.Count == 0) return;
            foreach (var lod in lods)
                if (lod is SkinnedMeshRenderer renderer && renderer.sharedMesh != null && Ours.TryGetValue(renderer.sharedMesh.GetInstanceID(), out var ours))
                    renderer.sharedMesh = ours.Original;
        }

        /// <summary>The .tmesh as a Unity mesh, built once per file and original mesh (bind poses and frame weights come from it).</summary>
        private static Mesh? MeshFor(string path, Mesh original, string modId)
        {
            var key = path + "|" + original.GetInstanceID();
            if (Built.TryGetValue(key, out var known)) return known;
            Mesh? mesh = null;
            try
            {
                TMesh t;
                using (var stream = File.OpenRead(path)) t = TMesh.Read(stream);
                var binds = original.bindposes;
                if (t.BoneCount != binds.Length)
                    throw new TMeshException($"made for {t.BoneCount} bones, but the game's mesh has {binds.Length} (game updated? rebuild the model in Tyrant)");
                TriangleOrder.Improve(t); // models built before Tyrant ordered them: up to three times the vertex work
                mesh = new Mesh();
                Build(mesh, t, original, binds);
            }
            catch (Exception ex) // whatever a damaged file causes: remembered below, so it is reported once and not read again
            {
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
                mesh = null;
                FrameworkMod.Log.Warning($"{modId}: model {Path.GetFileName(path)} could not be loaded ({ex.Message}); the animal keeps its own model.");
            }
            Built[key] = mesh;
            if (mesh != null) Ours[mesh.GetInstanceID()] = new ReplacementMesh(key, original, mesh);
            return mesh;
        }

        private static void Build(Mesh mesh, TMesh t, Mesh original, Matrix4x4[] binds)
        {
            var n = t.VertexCount;
            mesh.name = t.Name;
            mesh.indexFormat = t.Index32 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            // Unity copies the data on each call. Reuse both buffers for every growth shape.
            var positions = new Vector3[n];
            var normals = new Vector3[n];
            Fill(positions, t.Positions);
            Fill(normals, t.Normals);
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            if (t.Uv0.Length == n * 2)
            {
                var uv = new List<Vector2>(n);
                for (var i = 0; i < n; i++) uv.Add(new Vector2(t.Uv0[i * 2], t.Uv0[i * 2 + 1]));
                mesh.SetUVs(0, uv);
            }
            if (t.Colors.Length == n * 4)
            {
                var colors = new List<Color>(n);
                for (var i = 0; i < n; i++) colors.Add(new Color(t.Colors[i * 4], t.Colors[i * 4 + 1], t.Colors[i * 4 + 2], t.Colors[i * 4 + 3]));
                mesh.SetColors(colors);
            }
            if (t.BoneIndices.Length == n * 4)
            {
                var weights = new BoneWeight[n];
                for (var i = 0; i < n; i++)
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = t.BoneIndices[i * 4], boneIndex1 = t.BoneIndices[i * 4 + 1], boneIndex2 = t.BoneIndices[i * 4 + 2], boneIndex3 = t.BoneIndices[i * 4 + 3],
                        weight0 = t.BoneWeights[i * 4], weight1 = t.BoneWeights[i * 4 + 1], weight2 = t.BoneWeights[i * 4 + 2], weight3 = t.BoneWeights[i * 4 + 3],
                    };
                mesh.boneWeights = weights;
            }
            mesh.bindposes = t.BindPoses.Length == binds.Length * 16 && t.BindPoses.Length > 0 ? Binds(t.BindPoses) : binds;
            mesh.subMeshCount = t.SubMeshStarts.Length;
            for (var s = 0; s < t.SubMeshStarts.Length; s++)
            {
                mesh.SetTriangles(t.Indices, t.SubMeshStarts[s], t.SubMeshCounts[s], s, false);
            }
            for (var k = 0; k < t.Shapes.Length; k++)
            {
                var weight = k < original.blendShapeCount ? original.GetBlendShapeFrameWeight(k, 0) : 100f;
                Fill(positions, t.Shapes[k].PositionDeltas);
                Fill(normals, t.Shapes[k].NormalDeltas);
                mesh.AddBlendShapeFrame(t.Shapes[k].Name, weight, positions, normals, null);
            }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }

        /// <summary>A rig edit's bind poses: 16 floats per bone, Unity's m[row, col] row by row.</summary>
        private static Matrix4x4[] Binds(float[] v)
        {
            var binds = new Matrix4x4[v.Length / 16];
            for (var b = 0; b < binds.Length; b++)
            {
                var m = new Matrix4x4();
                for (var row = 0; row < 4; row++)
                    for (var col = 0; col < 4; col++) m[row, col] = v[b * 16 + row * 4 + col];
                binds[b] = m;
            }
            return binds;
        }

        private static void Fill(Vector3[] target, float[] values)
        {
            for (var i = 0; i < target.Length; i++)
                target[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
        }

        /// <summary>IAnimal.BaseData.speciesID, read by reflection so the repo needs no game assemblies.</summary>
        private static string? SpeciesOf(object animal)
        {
            var type = animal.GetType();
            if (!BaseDataProperty.TryGetValue(type, out var property)) BaseDataProperty[type] = property = AccessTools.Property(type, "BaseData");
            var data = property?.GetValue(animal, null);
            return data == null ? null : Traverse.Create(data).Field("speciesID").GetValue() as string;
        }
    }
}
