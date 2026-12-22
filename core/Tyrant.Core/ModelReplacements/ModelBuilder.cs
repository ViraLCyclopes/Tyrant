using System.Numerics;
using System.Text.Json;
using Tyrant.Core.Data;
using Tyrant.Core.Errors;
using Tyrant.Core.Models;
using Tyrant.Framework.Core;

namespace Tyrant.Core.ModelReplacements;

/// <summary>One converted level of detail: its .tmesh, its size, and the game LOD's size it replaces.</summary>
public sealed record ModelLodStats(string File, int Vertices, bool Index32, int Vanilla);

/// <summary>What building a model found: errors (then no .tmesh is written), warnings, and each LOD written; saved next to the .glb.</summary>
/// <remarks>
/// Origin: the user's own .glb the model was added from (outside the mod), with its stamp then, to notice a re-export.
/// RigHash: the rig edit the bind poses were built for ("" for none), to notice a changed rig; tagged
/// <see cref="ModelBuilder.TopBindsTag"/> when the rig edit moves the top skinned bone or the nodes above it.
/// Binds: the version of the bind poses' maths (0: before the top-bone fix of 0.2.0), so models built wrong before are rebuilt.
/// Simplifier: the version of <see cref="MeshDecimator"/> (0: before it could simplify flat-shaded parts), for the same reason.
/// </remarks>
public sealed record ModelReport(string Source, string Stamp, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings, IReadOnlyList<ModelLodStats> Lods,
    string? Origin = null, string? OriginStamp = null, string RigHash = "", int Binds = 0, int Simplifier = 0);

/// <summary>Turns the user's .glb into one .tmesh per game LOD: their own LOD meshes when present, else LOD 0 decimated.</summary>
public static class ModelBuilder
{
    /// <summary>A separate piece smaller than this share of the model's size counts as loose (an eye, a tooth, a claw).</summary>
    public const double LoosePartShare = 0.05;

    private static readonly JsonSerializerOptions Json = new(DataStore.ReadableJson) { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>"&lt;length&gt;|&lt;last write UTC ticks&gt;" of a file; empty when it does not exist.</summary>
    public static string Stamp(string glbPath)
    {
        var info = new FileInfo(glbPath);
        return info.Exists ? $"{info.Length}|{info.LastWriteTimeUtc.Ticks}" : "";
    }

    public static ModelReport? ReadReport(string modDir, string glbFile)
    {
        var path = Path.Combine(modDir, ModelFiles.Report(glbFile));
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ModelReport>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The bind poses' maths: 2 since the top skinned bone's frame was fixed (0.2.0); reports before have none (0).</summary>
    public const int BindsVersion = 2;

    /// <summary>The simplifier: 1 since flat-shaded parts get smaller too and no part takes the triangles of the others.</summary>
    public const int SimplifierVersion = 1;

    /// <summary>A far level this many times larger than the game's own ratio asks for: something in it could not be simplified.</summary>
    private const double FarTooLarge = 1.5;

    /// <summary>
    /// True for a model with a far level an older simplifier could not make small enough: what it lacked was taken out of the
    /// other parts, so the body may be crushed. Made again once; the others would come out the same and are left alone.
    /// </summary>
    private static bool HasPoorFarLevels(ModelReport report) =>
        report is { Simplifier: < SimplifierVersion, Lods.Count: > 1 } && report.Lods[0] is { Vertices: > 0, Vanilla: > 0 } near
        && report.Lods.Skip(1).Any(l => l.Vertices > FarTooLarge * near.Vertices * l.Vanilla / near.Vanilla);

    /// <summary>Ends the rig hash of a model whose rig edit moves the top skinned bone or a node above it (built since the fix).</summary>
    public const string TopBindsTag = "+binds2";

    /// <summary>The rig hash a build records: the rig edit's, tagged when it moves the top skinned bone or the nodes above it.</summary>
    public static string RigHash(PrefabModel game, IReadOnlyDictionary<string, RigOffset>? rig) =>
        RigEdit.Hash(rig) + (RigBinds.TouchesTopFrame(game, rig) ? TopBindsTag : "");

    /// <summary>
    /// True when the model was never built, its .glb or its rig edit changed since, a built .tmesh is gone, or an older Tyrant
    /// made a poor far level (<see cref="HasPoorFarLevels"/>). With
    /// <paramref name="game"/> (read only when needed), also a model built before the top-bone fix whose rig edit moves the
    /// top skinned bone or a node above it: its bind poses were made wrong. Without it such a model is not noticed.
    /// </summary>
    public static bool IsStale(string modDir, string glbFile, IReadOnlyDictionary<string, RigOffset>? rig = null, Func<PrefabModel>? game = null)
    {
        var report = ReadReport(modDir, glbFile);
        if (report is null || report.Stamp != Stamp(Path.Combine(modDir, glbFile))) return true;
        if (HasPoorFarLevels(report)) return true;
        var (recorded, hash) = (report.RigHash ?? "", RigEdit.Hash(rig));
        if (report.Binds >= BindsVersion)
        {
            // The tag follows from the rig edit and the species, both the same when the hash is.
            if (recorded != hash && recorded != hash + TopBindsTag) return true;
        }
        else if (recorded != hash || (rig is { Count: > 0 } && game is not null && RigBinds.TouchesTopFrame(game(), rig))) return true;
        return report.Errors.Count == 0 && report.Lods.Any(l => !File.Exists(Path.Combine(modDir, l.File)));
    }

    /// <summary>
    /// Marks a report from before the top-bone fix as current when its rig edit leaves the top bone alone (checked with
    /// IsStale and the game first): its bind poses are what the fix makes, so later checks need not read the game again.
    /// </summary>
    public static void MarkBindsCurrent(string modDir, string glbFile)
    {
        if (ReadReport(modDir, glbFile) is { Binds: < BindsVersion } report) Save(modDir, glbFile, report with { Binds = BindsVersion });
    }

    /// <summary>True when the user's own .glb (where the model was added from) changed since then: a re-export to import again.</summary>
    public static bool OriginChanged(ModelReport report) =>
        report.Origin is { } origin && File.Exists(origin) && Stamp(origin) != report.OriginStamp;

    /// <param name="origin">The user's .glb the model is added from; a rebuild keeps the one recorded before.</param>
    /// <param name="rig">The rig edit the model is made for: its bind poses are the edited skeleton's.</param>
    public static ModelReport Build(string modDir, string glbFile, PrefabModel game, string? origin = null, IReadOnlyDictionary<string, RigOffset>? rig = null)
    {
        var glbPath = Path.Combine(modDir, glbFile);
        var stamp = Stamp(glbPath);
        var previous = origin is null ? ReadReport(modDir, glbFile) : null;
        var (from, fromStamp) = origin is not null ? (origin, Stamp(origin)) : (previous?.Origin, previous?.OriginStamp);
        ModelReport Report(IReadOnlyList<string> errors, IReadOnlyList<string> warnings, IReadOnlyList<ModelLodStats> lods) =>
            new(glbFile, stamp, errors, warnings, lods, from, fromStamp, RigHash(game, rig), BindsVersion, SimplifierVersion);
        var renderers = GameRenderers(game);
        IReadOnlyList<ImportedMesh> imported;
        try
        {
            imported = GlbModelReader.Read(glbPath);
        }
        catch (TyrantException ex)
        {
            return Save(modDir, glbFile, Report([ex.Message], [], []));
        }
        if (renderers.Count == 0)
            return Save(modDir, glbFile, Report(["The game prefab has no skinned mesh to replace."], [], []));

        var errors = new List<string>();
        var warnings = new List<string>();
        imported = PickMeshes(imported, renderers[0].Bones.Select(b => b.Name).ToHashSet(StringComparer.Ordinal), warnings, errors);
        if (errors.Count > 0) return Save(modDir, glbFile, Report(errors, warnings, []));
        var fitted = new List<MeshData>();
        var binds = renderers.Select(r => rig is { Count: > 0 } ? RigBinds.Edited(game, r, rig) : null).ToList();
        for (var lod = 0; lod < renderers.Count; lod++)
        {
            var game0 = renderers[lod];
            var own = imported.FirstOrDefault(m => m.Lod == lod);
            if (own is not null)
            {
                var fit = ModelFitter.Fit(own, game0, game0.Materials.Select(m => m.Name).ToList(), binds[lod]);
                errors.AddRange(fit.Errors.Select(e => lod == 0 ? e : $"LOD {lod}: {e}"));
                warnings.AddRange(fit.Warnings.Select(w => lod == 0 ? w : $"LOD {lod}: {w}"));
                if (fit.Mesh is not null) fitted.Add(fit.Mesh);
            }
            else if (lod > 0 && fitted.Count == lod)
            {
                // No mesh of their own for this LOD: decimate LOD 0 to the game's own triangle ratio (seam copies make vertex
                // counts a poor measure of detail).
                var ratio = renderers[0].Mesh.TriangleCount == 0 ? 1.0 : (double)game0.Mesh.TriangleCount / renderers[0].Mesh.TriangleCount;
                // Where the game's own LOD leaves out the small separate pieces (eyes, teeth), so does ours: the body gets the triangles.
                var source = MeshDecimator.LooseParts(game0.Mesh, LoosePartShare) == 0 ? MeshDecimator.RemoveLooseParts(fitted[0], LoosePartShare) : fitted[0];
                fitted.Add(MeshDecimator.Decimate(source, Math.Max(1, (int)Math.Round(fitted[0].TriangleCount * ratio))));
            }
            else if (lod == 0)
            {
                errors.Add("The .glb has no main mesh (LOD 0): name your mesh without a _LOD1 / _LOD2 suffix.");
                break;
            }
        }
        if (errors.Count > 0 || fitted.Count != renderers.Count)
            return Save(modDir, glbFile, Report(errors.Distinct().ToList(), warnings.Distinct().ToList(), []));

        var lods = new List<ModelLodStats>();
        for (var lod = 0; lod < fitted.Count; lod++)
        {
            var file = ModelFiles.Lod(glbFile, lod);
            var tmesh = ToTMesh(fitted[lod], renderers[lod].Bones.Count, stamp, binds[lod]);
            var path = Path.Combine(modDir, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = File.Create(path)) tmesh.Write(stream);
            lods.Add(new ModelLodStats(file, tmesh.VertexCount, tmesh.Index32, renderers[lod].Mesh.VertexCount));
        }
        return Save(modDir, glbFile, Report([], warnings.Distinct().ToList(), lods));
    }

    /// <summary>The prefab's skinned renderers in LOD order: by a _LOD&lt;n&gt; suffix on the renderer or its mesh, then most vertices first.</summary>
    public static IReadOnlyList<RendererModel> GameRenderers(PrefabModel game) =>
        game.Renderers.Where(r => r.IsSkinned)
            .OrderBy(r => GlbModelReader.HasLodSuffix(r.Name) ? GlbModelReader.LodOf(r.Name) : GlbModelReader.LodOf(r.Mesh.Name))
            .ThenByDescending(r => r.Mesh.VertexCount)
            .ToList();

    private static ModelReport Save(string modDir, string glbFile, ModelReport report)
    {
        var path = Path.Combine(modDir, ModelFiles.Report(glbFile));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(report, Json));
        return report;
    }

    /// <param name="bindPoses">A rig edit's bind poses (stored, format 2); null keeps the game's (not stored).</param>
    internal static TMesh ToTMesh(MeshData mesh, int boneCount, string stamp, Matrix4x4[]? bindPoses = null)
    {
        var n = mesh.VertexCount;
        var min = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
        var max = new[] { float.MinValue, float.MinValue, float.MinValue };
        foreach (var p in mesh.Positions)
        {
            min[0] = Math.Min(min[0], p.X); min[1] = Math.Min(min[1], p.Y); min[2] = Math.Min(min[2], p.Z);
            max[0] = Math.Max(max[0], p.X); max[1] = Math.Max(max[1], p.Y); max[2] = Math.Max(max[2], p.Z);
        }
        var result = new TMesh
        {
            Name = mesh.Name, SourceStamp = stamp, VertexCount = n,
            Positions = mesh.Positions.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray(),
            Normals = mesh.Normals.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray(),
            Uv0 = mesh.Uv0.SelectMany(p => new[] { p.X, p.Y }).ToArray(),
            Colors = mesh.Colors.SelectMany(c => new[] { c.X, c.Y, c.Z, c.W }).ToArray(),
            BoneIndices = mesh.Skin.SelectMany(s => new[] { s.I0, s.I1, s.I2, s.I3 }).ToArray(),
            BoneWeights = mesh.Skin.SelectMany(s => new[] { s.W0, s.W1, s.W2, s.W3 }).ToArray(),
            BoneCount = boneCount,
            Indices = mesh.Indices.Select(i => (int)i).ToArray(),
            SubMeshStarts = mesh.SubMeshes.Select(s => s.FirstIndex).ToArray(),
            SubMeshCounts = mesh.SubMeshes.Select(s => s.IndexCount).ToArray(),
            Index32 = n > ushort.MaxValue,
            Shapes = mesh.BlendShapes.Select(shape =>
            {
                var dp = new float[n * 3];
                var dn = new float[n * 3];
                for (var k = 0; k < shape.VertexIndices.Length; k++)
                {
                    var v = shape.VertexIndices[k];
                    dp[v * 3] = shape.PositionDeltas[k].X; dp[v * 3 + 1] = shape.PositionDeltas[k].Y; dp[v * 3 + 2] = shape.PositionDeltas[k].Z;
                    dn[v * 3] = shape.NormalDeltas[k].X; dn[v * 3 + 1] = shape.NormalDeltas[k].Y; dn[v * 3 + 2] = shape.NormalDeltas[k].Z;
                }
                return new TMeshShape { Name = shape.Name, PositionDeltas = dp, NormalDeltas = dn };
            }).ToArray(),
            BoundsMin = n == 0 ? new float[3] : min,
            BoundsMax = n == 0 ? new float[3] : max,
            BindPoses = bindPoses is null ? [] : UnityBinds(bindPoses),
        };
        TriangleOrder.Improve(result);
        return result;
    }

    /// <summary>
    /// One mesh per LOD. Extra meshes skinned to another skeleton (a model ported from another game, still in the file) are
    /// ignored with a warning; two on the game's skeleton for one LOD must be joined or named …_LOD1 / …_LOD2.
    /// </summary>
    public static IReadOnlyList<ImportedMesh> PickMeshes(IReadOnlyList<ImportedMesh> imported, IReadOnlySet<string> gameBones, List<string> warnings, List<string> errors)
    {
        static string Names(IEnumerable<ImportedMesh> meshes) => string.Join(", ", meshes.Select(m => m.Name.Trim()));
        bool OnGameSkeleton(ImportedMesh m) => m.JointNames.Length > 0 && m.JointNames.Count(gameBones.Contains) * 2 >= m.JointNames.Length;
        var picked = new List<ImportedMesh>();
        foreach (var group in imported.GroupBy(m => m.Lod).OrderBy(g => g.Key))
        {
            var meshes = group.ToList();
            if (meshes.Count == 1)
            {
                picked.Add(meshes[0]);
                continue;
            }
            var onRig = meshes.Where(OnGameSkeleton).ToList();
            var lod = group.Key == 0 ? "" : $"LOD {group.Key}: ";
            if (onRig.Count == 1)
            {
                picked.Add(onRig[0]);
                var others = meshes.Except(onRig).ToList();
                warnings.Add($"{lod}{Names(others)} {(others.Count == 1 ? "is" : "are")} not on the game's skeleton and {(others.Count == 1 ? "was" : "were")} ignored; {onRig[0].Name.Trim()} is the model. (In Blender, export with Limit to: Selected Objects to leave such meshes out.)");
            }
            else if (onRig.Count == 0)
                errors.Add($"{lod}None of the meshes in the file ({Names(meshes)}) is on the game's skeleton. Parent your model to the game's armature from Tyrant's export (Armature Deform).");
            else
                errors.Add($"{lod}The file has {onRig.Count} meshes on the game's skeleton for LOD {group.Key} ({Names(onRig)}). Join them in Blender (Ctrl+J) or name the extra ones …_LOD1 / …_LOD2.");
        }
        return picked;
    }

    /// <summary>A .tmesh back as a mesh (for previews), with the game renderer's bind poses.</summary>
    /// <summary>System.Numerics bind poses (row vectors) → Unity's m[row, col] row by row (Unity's matrix is their transpose).</summary>
    internal static float[] UnityBinds(Matrix4x4[] binds)
    {
        var values = new float[binds.Length * 16];
        for (var b = 0; b < binds.Length; b++)
            for (var row = 0; row < 4; row++)
                for (var col = 0; col < 4; col++) values[b * 16 + row * 4 + col] = binds[b][col, row];
        return values;
    }

    /// <param name="bindPoses">The game's bind poses, used unless the .tmesh carries its own (a rig edit).</param>
    internal static MeshData FromTMesh(TMesh t, Matrix4x4[] bindPoses)
    {
        if (t.BindPoses.Length == bindPoses.Length * 16 && t.BindPoses.Length > 0)
        {
            var own = new Matrix4x4[bindPoses.Length];
            for (var b = 0; b < own.Length; b++)
                for (var row = 0; row < 4; row++)
                    for (var col = 0; col < 4; col++) own[b][col, row] = t.BindPoses[b * 16 + row * 4 + col];
            bindPoses = own;
        }
        var n = t.VertexCount;
        Vector3 V3(float[] a, int i) => new(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);
        var shapes = t.Shapes.Select(shape =>
        {
            var changed = Enumerable.Range(0, n).Where(i => V3(shape.PositionDeltas, i) != Vector3.Zero || V3(shape.NormalDeltas, i) != Vector3.Zero).ToArray();
            return new BlendShape(shape.Name, changed, changed.Select(i => V3(shape.PositionDeltas, i)).ToArray(), changed.Select(i => V3(shape.NormalDeltas, i)).ToArray());
        }).ToArray();
        return new MeshData
        {
            Name = t.Name,
            Positions = Enumerable.Range(0, n).Select(i => V3(t.Positions, i)).ToArray(),
            Normals = Enumerable.Range(0, n).Select(i => V3(t.Normals, i)).ToArray(),
            Uv0 = t.Uv0.Length == n * 2 ? Enumerable.Range(0, n).Select(i => new Vector2(t.Uv0[i * 2], t.Uv0[i * 2 + 1])).ToArray() : [],
            Colors = t.Colors.Length == n * 4 ? Enumerable.Range(0, n).Select(i => new Vector4(t.Colors[i * 4], t.Colors[i * 4 + 1], t.Colors[i * 4 + 2], t.Colors[i * 4 + 3])).ToArray() : [],
            Skin = t.BoneIndices.Length == n * 4
                ? Enumerable.Range(0, n).Select(i => new BoneWeight4(t.BoneIndices[i * 4], t.BoneIndices[i * 4 + 1], t.BoneIndices[i * 4 + 2], t.BoneIndices[i * 4 + 3],
                    t.BoneWeights[i * 4], t.BoneWeights[i * 4 + 1], t.BoneWeights[i * 4 + 2], t.BoneWeights[i * 4 + 3])).ToArray()
                : [],
            Indices = t.Indices.Select(i => (uint)i).ToArray(),
            SubMeshes = t.SubMeshStarts.Select((start, s) => new SubMesh(start, t.SubMeshCounts[s], 0)).ToArray(),
            BindPoses = bindPoses,
            BlendShapes = shapes,
        };
    }
}
