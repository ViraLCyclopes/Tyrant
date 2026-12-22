using Tyrant.Core.Assets;
using Tyrant.Core.Blender;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Core.Models;
using Tyrant.Core.ModelReplacements;
using Tyrant.Core.Mods;
using Tyrant.Core.Workspaces;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Tests;

public class ModProjectModelsTests
{
    private static (FakeGame Game, Workspace Ws, GameInstall Install, ModProject Mod, FakeAssetReader Reader, string Glb) Setup()
    {
        var game = new FakeGame();
        var install = new GameInstall(game.Root, null);
        var ws = Workspace.Create(Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"), "ws"), install);
        SkinDumps.Write(ws.DataDir);
        var prefab = ModelFixture.Prefab(ModelFixture.Triangle(name: "Carch_LOD00"), skinned: true);
        prefab = prefab with { Renderers = [prefab.Renderers[0] with { Materials = [new MaterialModel("Carch", [])] }] };
        var reader = new FakeAssetReader { PrefabModelToReturn = prefab };
        var glb = Path.Combine(ws.Dir, "carch-edit.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);
        return (game, ws, install, ModProject.Create(ws, "big-carch", null, null), reader, glb);
    }

    private static AssetIndex Index() => new() { Assets = [.. SkinDumps.Textures, SkinDumps.Prefab] };

    [Fact]
    public void Replacing_a_species_model_records_it_and_builds_its_files()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        var entry = Assert.Single(mod.Manifest.Models);
        Assert.Equal("Carcharodontosaurus", entry.Target);
        Assert.Equal(SkinDumps.Prefab.ContainerPath, entry.Key);
        Assert.Matches(@"^models/carcharodontosaurus-[0-9a-f]{8}\.glb$", entry.File);
        Assert.True(File.Exists(Path.Combine(mod.Dir, ModelFiles.Lod(entry.File, 0))));
        Assert.Equal(entry.File, ModProject.Open(ws, "big-carch").Manifest.Models[0].File); // saved
    }

    [Fact]
    public void The_assets_tab_names_the_prefab_and_tyrant_finds_its_species()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, SkinDumps.Prefab.Ref, null);

        Assert.Equal("Carcharodontosaurus", Assert.Single(mod.Manifest.Models).Target);
    }

    [Fact]
    public void A_prefab_that_is_no_species_is_refused_for_now()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var fence = new AssetRecord("@data/sharedassets0.assets", 30593, "GameObject", "Fence_AdobeClay_Segment_1m", null, null, null);

        var ex = Assert.Throws<TyrantException>(() =>
            mod.ReplaceModel(install, new AssetIndex { Assets = [fence] }, SpeciesSkinsReader.Load(ws), reader, glb, null, fence.Ref, null));

        Assert.Contains("objects come in a later update", ex.Message);
    }

    [Fact]
    public void A_skin_model_is_recorded_on_the_skin()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.AddSkin(ws, install, Index(), reader, SpeciesSkinsReader.Load(ws), "Carcharodontosaurus", "Spiked", "1",
            new SkinTemplateOptions(Male: true, Female: false, Maps: false));
        var skinId = mod.Manifest.Skins[0].Id;

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId);

        Assert.Matches($@"^models/carcharodontosaurus-{skinId}-[0-9a-f]{{8}}\.glb$", mod.Manifest.Skins[0].Model);
        Assert.Empty(mod.Manifest.Models);
        var original = mod.Manifest.Skins[0].Model!;
        File.AppendAllText(glb, " ");
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId);
        Assert.False(File.Exists(Path.Combine(mod.Dir, original)));
        Assert.True(File.Exists(Path.Combine(mod.Dir, mod.Manifest.Skins[0].Model!)));
    }

    [Fact]
    public void A_model_with_errors_is_refused_and_mod_json_is_unchanged()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        reader.PrefabModelToReturn = reader.PrefabModelToReturn! with
        { Renderers = [reader.PrefabModelToReturn.Renderers[0] with { Materials = [new MaterialModel("Stego", []), new MaterialModel("Eyes", [])] }] };
        var before = File.ReadAllText(Path.Combine(mod.Dir, "mod.json"));

        var ex = Assert.Throws<TyrantException>(() => mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null));

        Assert.Contains("Carch", ex.Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(mod.Dir, "mod.json")));
    }

    [Fact]
    public void Replacing_twice_retires_only_the_previous_generated_files()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var first = mod.Manifest.Models[0].File;
        File.AppendAllText(glb, " "); // a re-export: different content

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        Assert.NotEqual(first, Assert.Single(mod.Manifest.Models).File);
        Assert.False(File.Exists(Path.Combine(mod.Dir, first)));
        Assert.False(File.Exists(Path.Combine(mod.Dir, ModelFiles.Lod(first, 0))));
        Assert.False(File.Exists(Path.Combine(mod.Dir, ModelFiles.Report(first))));
        Assert.True(File.Exists(glb));
        Assert.True(File.Exists(Path.Combine(mod.Dir, mod.Manifest.Models[0].File)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Replacement_preserves_shared_or_hand_edited_files(bool shared)
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var species = SpeciesSkinsReader.Load(ws);
        mod.ReplaceModel(install, Index(), species, reader, glb, "Carcharodontosaurus", null, null);
        var first = mod.Manifest.Models[0].File;
        if (shared)
        {
            mod.AddSkin(ws, install, Index(), reader, species, "Carcharodontosaurus", "Spiked", "1",
                new SkinTemplateOptions(Male: true, Female: false, Maps: false));
            mod.Manifest.Skins[0].Model = first;
        }
        else File.AppendAllText(Path.Combine(mod.Dir, first), "hand edited");
        File.AppendAllText(glb, " ");
        mod.ReplaceModel(install, Index(), species, reader, glb, "Carcharodontosaurus", null, null);
        Assert.True(File.Exists(Path.Combine(mod.Dir, first)));
        Assert.True(File.Exists(Path.Combine(mod.Dir, ModelFiles.Lod(first, 0))));
        Assert.True(File.Exists(Path.Combine(mod.Dir, ModelFiles.Report(first))));
    }

    [Fact]
    public void A_changed_glb_is_rebuilt_on_check()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        File.SetLastWriteTimeUtc(Path.Combine(mod.Dir, mod.Manifest.Models[0].File), DateTime.UtcNow.AddMinutes(5));

        var rebuilt = mod.RebuildStaleModels(install, Index(), SpeciesSkinsReader.Load(ws), reader);

        Assert.Single(rebuilt);
        Assert.False(ModelBuilder.IsStale(mod.Dir, mod.Manifest.Models[0].File));
    }

    [Fact]
    public void Removing_a_model_retires_its_files()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var file = mod.Manifest.Models[0].File;

        mod.RemoveModel("Carcharodontosaurus", null);

        Assert.Empty(mod.Manifest.Models);
        Assert.False(File.Exists(Path.Combine(mod.Dir, file)));
        Assert.False(File.Exists(Path.Combine(mod.Dir, ModelFiles.Report(file))));
        Assert.True(File.Exists(glb));
    }

    [Fact]
    public void Replacing_a_model_keeps_the_materials_of_the_species()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.SetSpeciesMaterials(Index(), SpeciesSkinsReader.Load(ws), "carcharodontosaurus", """{"Carch":{"iridescence":{"strength":0.5}}}""");

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        var entry = Assert.Single(ModProject.Open(ws, mod.Id).Manifest.Models);
        Assert.NotEqual("", entry.File);
        Assert.Equal(0.5f, ModProject.Open(ws, mod.Id).Manifest.SpeciesMaterials["Carcharodontosaurus"]["Carch"].Iridescence!.Strength!.Normal);
    }

    [Fact]
    public void Removing_a_model_or_its_rig_edit_keeps_the_species_materials()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        mod.SetSpeciesMaterials(Index(), SpeciesSkinsReader.Load(ws), "Carcharodontosaurus", """{"Carch":{"iridescence":{"strength":0.5}}}""");

        mod.RemoveModel("Carcharodontosaurus", null);
        mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, null);

        var reopened = ModProject.Open(ws, mod.Id);
        Assert.Empty(reopened.Manifest.Models); // materials keep no models entry
        Assert.Equal(0.5f, reopened.SpeciesMaterial("Carcharodontosaurus", "Carch")!.Iridescence!.Strength!.Normal);
    }

    [Fact]
    public void Check_reports_a_missing_model_file()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        File.Delete(Path.Combine(mod.Dir, mod.Manifest.Models[0].File));

        var result = new ModChecker(_ => (2, 2)).Check(mod, Index(), SpeciesSkinsReader.Load(ws));

        Assert.Contains(result.Errors, e => e.Contains("Carcharodontosaurus") && e.Contains("is missing"));
    }

    [Fact]
    public void Check_reports_a_models_build_errors()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var file = mod.Manifest.Models[0].File;
        var broken = reader.PrefabModelToReturn! with { Renderers = [reader.PrefabModelToReturn.Renderers[0] with { Materials = [new MaterialModel("Stego", []), new MaterialModel("Eyes", [])] }] };
        ModelBuilder.Build(mod.Dir, file, broken); // as a rebuild after a game update would

        var result = new ModChecker(_ => (2, 2)).Check(mod, Index(), SpeciesSkinsReader.Load(ws));

        Assert.Contains(result.Errors, e => e.StartsWith("Model of Carcharodontosaurus:") && e.Contains("Carch"));
    }

    [Fact]
    public void Check_says_when_the_users_own_glb_changed_since_it_was_added()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        File.AppendAllText(glb, " "); // re-exported from Blender over the same file
        File.SetLastWriteTimeUtc(glb, DateTime.UtcNow.AddMinutes(5));

        var result = new ModChecker(_ => (2, 2)).Check(mod, Index(), SpeciesSkinsReader.Load(ws));

        Assert.Contains(result.Warnings, w => w.Contains("carch-edit.glb") && w.Contains("changed since you added it") && w.Contains("Re-import"));
        Assert.Equal(Path.GetFullPath(glb), ModelBuilder.ReadReport(mod.Dir, mod.Manifest.Models[0].File)!.Origin);
    }

    [Fact]
    public void A_rebuild_keeps_where_the_model_came_from()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var file = mod.Manifest.Models[0].File;

        ModelBuilder.Build(mod.Dir, file, reader.PrefabModelToReturn!);

        Assert.Equal(Path.GetFullPath(glb), ModelBuilder.ReadReport(mod.Dir, file)!.Origin);
    }

    [Fact]
    public void A_model_file_outside_the_mod_is_an_error_and_never_built()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var outside = Path.Combine(ws.Dir, "evil.glb");
        File.Copy(glb, outside);
        mod.Manifest.Models.Add(new ModelReplacement { Target = "Carcharodontosaurus", File = "../../evil.glb" });
        mod.Save();

        var result = new ModChecker(_ => (2, 2)).Check(mod, Index(), SpeciesSkinsReader.Load(ws));
        mod.RebuildStaleModels(install, Index(), SpeciesSkinsReader.Load(ws), reader);

        Assert.Contains(result.Errors, e => e.Contains("evil.glb") && e.Contains("outside the mod"));
        Assert.False(File.Exists(Path.Combine(ws.Dir, "evil.model.json")));
        Assert.False(File.Exists(Path.Combine(ws.Dir, "evil.lod0.tmesh")));
    }

    [Fact]
    public void A_mod_with_only_a_model_is_not_empty()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        var result = new ModChecker(_ => (2, 2)).Check(mod, Index(), SpeciesSkinsReader.Load(ws));

        Assert.DoesNotContain(result.Warnings, w => w.Contains("does nothing yet"));
    }

    private sealed class CopyConverter(string glb) : IModelConverter
    {
        public int Calls;
        public void FbxToGlb(string fbx, string target) { Calls++; File.Copy(glb, target, overwrite: true); }
        public IReadOnlyDictionary<string, string> GlbToFbx(IReadOnlyList<(string Glb, string Fbx)> pairs) => throw new NotSupportedException();
    }

    private sealed class FailingConverter : IModelConverter
    {
        public void FbxToGlb(string fbx, string target) => throw new TyrantException(TyrantErrorCode.BlenderFailed, "Blender could not convert broken.fbx: RuntimeError: the FBX has no mesh");
        public IReadOnlyDictionary<string, string> GlbToFbx(IReadOnlyList<(string Glb, string Fbx)> pairs) => throw new NotSupportedException();
    }

    [Fact]
    public void An_fbx_model_records_the_fbx_as_its_origin()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var fbx = Path.Combine(ws.Dir, "carch-edit.FBX");
        File.WriteAllText(fbx, "fbx");
        var converter = new CopyConverter(glb);

        var report = mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, fbx, "Carcharodontosaurus", null, null, () => converter);

        Assert.Equal(1, converter.Calls);
        Assert.Equal(Path.GetFullPath(fbx), report.Origin);
        Assert.Matches(@"\.glb$", Assert.Single(mod.Manifest.Models).File); // the mod keeps a glb
    }

    [Fact]
    public void A_broken_fbx_leaves_the_mod_unchanged_and_says_why()
    {
        var (game, ws, install, mod, reader, _) = Setup();
        using var _ = game;
        var fbx = Path.Combine(ws.Dir, "broken.fbx");
        File.WriteAllText(fbx, "nope");

        var ex = Assert.Throws<TyrantException>(() =>
            mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, fbx, "Carcharodontosaurus", null, null, () => new FailingConverter()));

        Assert.Contains("the FBX has no mesh", ex.Message);
        Assert.Empty(ModProject.Open(ws, "big-carch").Manifest.Models);
        var models = Path.Combine(mod.Dir, ModProject.ModelsFolder);
        Assert.False(Directory.Exists(models) && Directory.EnumerateFiles(models).Any());
    }

    [Fact]
    public void An_fbx_without_a_converter_says_fbx_needs_blender()
    {
        var (game, ws, install, mod, reader, _) = Setup();
        using var _ = game;
        var fbx = Path.Combine(ws.Dir, "x.fbx");
        File.WriteAllText(fbx, "fbx");

        var ex = Assert.Throws<TyrantException>(() => mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, fbx, "Carcharodontosaurus", null, null));

        Assert.Equal(TyrantErrorCode.BlenderMissing, ex.Code);
        Assert.StartsWith("FBX needs Blender", ex.Message);
    }

    [Theory]
    [InlineData("Hip", true)] // the top skinned bone: built with the old binds
    [InlineData("Tail", false)] // below it: the same binds as before
    public void Check_rebuilds_a_top_bone_rig_edit_built_before_the_bind_fix_and_only_that(string bone, bool rebuilds)
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var rig = new Dictionary<string, RigOffset> { [bone] = new RigOffset { Move = new RigVector3(0, 0.1f, 0), Rotate = RigQuaternion.Identity, Scale = RigVector3.One } };
        mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, rig);
        var file = mod.Manifest.Models[0].File;
        // The report as a build before the fix wrote it: the bare rig hash, no bind version.
        var path = Path.Combine(mod.Dir, ModelFiles.Report(file));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["rigHash"] = RigEdit.Hash(mod.RigOfFile(file));
        json.Remove("binds");
        File.WriteAllText(path, json.ToJsonString());

        var rebuilt = mod.RebuildStaleModels(install, Index(), SpeciesSkinsReader.Load(ws), reader);

        Assert.Equal(rebuilds ? [file] : [], rebuilt);
        reader.PrefabModelToReturn = null; // the game is not read again: the report now says which binds it has
        Assert.Empty(mod.RebuildStaleModels(install, Index(), SpeciesSkinsReader.Load(ws), reader));
    }

    private static Dictionary<string, RigOffset> TailRig() => new()
    {
        ["Tail"] = new RigOffset { Move = new RigVector3(0, 0, -0.5f), Rotate = RigQuaternion.Identity, Scale = RigVector3.One },
    };

    private static string AddSkin(Workspace ws, GameInstall install, ModProject mod, FakeAssetReader reader)
    {
        mod.AddSkin(ws, install, Index(), reader, SpeciesSkinsReader.Load(ws), "Carcharodontosaurus", "Long", "1",
            new SkinTemplateOptions(Male: true, Female: false, Maps: false));
        return mod.Manifest.Skins[0].Id;
    }

    [Fact]
    public void A_model_sent_with_a_rig_records_it_and_builds_for_it()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var skinId = AddSkin(ws, install, mod, reader);

        var report = mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId, rig: TailRig());

        Assert.Equal(RigEdit.Hash(TailRig()), report.RigHash);
        Assert.Equal(-0.5f, ModProject.Open(ws, "big-carch").Manifest.Skins[0].Rig!["Tail"].Move.Z);
        Assert.Equal(RigEdit.Hash(TailRig()), RigEdit.Hash(mod.RigOfFile(mod.Manifest.Skins[0].Model!)));
    }

    [Fact]
    public void Replacing_a_model_with_no_rig_given_keeps_the_rig_and_an_empty_one_clears_it()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var skinId = AddSkin(ws, install, mod, reader);
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId, rig: TailRig());

        var kept = mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId);
        Assert.NotNull(mod.Manifest.Skins[0].Rig);
        Assert.Equal(RigEdit.Hash(TailRig()), kept.RigHash);

        var cleared = mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, null, null, skinId, rig: new Dictionary<string, RigOffset>());
        Assert.Null(mod.Manifest.Skins[0].Rig);
        Assert.Equal("", cleared.RigHash);
    }

    [Fact]
    public void A_species_rig_edit_that_stretches_the_neck_keeps_its_head_look_correction()
    {
        var (game, ws, install, mod, reader, _) = Setup();
        using var _1 = game;
        // Spine → Neck.001 → Neck.002 → Neck.003 → Head, 0.3 apart; AnimalSetup lists the necks.
        var root = new SkeletonNode("Carch", System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One);
        SkeletonNode Add(SkeletonNode parent, string name, float y, float z)
        {
            var node = new SkeletonNode(name, new System.Numerics.Vector3(0, y, z), System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One, parent);
            parent.Children.Add(node);
            return node;
        }
        var spine = Add(root, "Spine", 1, 0);
        var n1 = Add(spine, "Neck.001", 0.1f, 0.3f);
        var n2 = Add(n1, "Neck.002", 0, 0.3f);
        var n3 = Add(n2, "Neck.003", 0, 0.3f);
        var head = Add(n3, "Head", 0, 0.3f);
        reader.PrefabModelToReturn = new PrefabModel("Carch", root, [], []) { Setup = new AnimalSetupBones(head, [n1, n2, n3]) };
        var stretch = new Dictionary<string, RigOffset> { ["Neck.003"] = RigOffset.Identity with { Move = new RigVector3(0, 0, 0.3f) } };
        mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, stretch);

        Assert.False(mod.RefreshHeadRigs(install, Index(), SpeciesSkinsReader.Load(ws), reader, _ => null)); // locomotion unknown: left alone
        Assert.True(mod.RefreshHeadRigs(install, Index(), SpeciesSkinsReader.Load(ws), reader, _ => true));

        var saved = Assert.Single(ModProject.Open(ws, "big-carch").Manifest.Models);
        Assert.Equal(1.2f / 0.9f, saved.HeadRig!.LengthScale, 4);
        Assert.Equal(RigEdit.Hash(stretch), saved.HeadRig.RigHash);

        // Measured for this rig edit: not measured again (a prefab without AnimalSetup would otherwise clear it).
        reader.PrefabModelToReturn = reader.PrefabModelToReturn with { Setup = null };
        Assert.False(mod.RefreshHeadRigs(install, Index(), SpeciesSkinsReader.Load(ws), reader, _ => true));
        Assert.NotNull(Assert.Single(mod.Manifest.Models).HeadRig);

        // A Check warns about this mod's skins with their own model or rig: they keep their own neck.
        mod.Manifest.Skins.Add(new SkinEntry { Id = "plain", Species = "Carcharodontosaurus", Name = "Plain", Base = "0", Male = new() { ["diffuse"] = "skins/plain/male_D.png" }, Rig = new() { ["Tail"] = RigOffset.Identity } });
        var check = new ModChecker(_ => null).Check(mod, null, null);
        Assert.Contains(check.Warnings, w => w.Contains("Rig edit of Carcharodontosaurus") && w.Contains("plain"));
    }

    [Fact]
    public void Replacing_the_model_of_a_species_rig_edit_keeps_its_head_look_correction()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _1 = game;
        var rig = TailRig();
        var correction = new HeadRigCorrection(1.25f, RigQuaternion.Identity, RigQuaternion.Identity, RigEdit.Hash(rig));
        mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, rig);
        mod.Manifest.Models[0].HeadRig = correction;

        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        Assert.Equal(1.25f, Assert.Single(ModProject.Open(ws, "big-carch").Manifest.Models).HeadRig!.LengthScale, 5);
    }

    [Fact]
    public void A_species_rig_without_a_model_is_its_own_entry_with_no_model_file()
    {
        var (game, ws, install, mod, reader, _) = Setup();
        using var _1 = game;

        var report = mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, TailRig());

        Assert.Null(report);
        var entry = Assert.Single(ModProject.Open(ws, "big-carch").Manifest.Models);
        Assert.Equal(("Carcharodontosaurus", ""), (entry.Target, entry.File));
        Assert.Empty(mod.ModelEntries());
        Assert.Empty(mod.AllModelEntries());
        Assert.NotNull(mod.RigOf("Carcharodontosaurus", null));

        mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, null);
        Assert.Empty(ModProject.Open(ws, "big-carch").Manifest.Models);
    }

    [Fact]
    public void Setting_the_rig_of_a_model_rebuilds_it_and_removing_the_model_keeps_the_rig()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);

        var report = mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", null, TailRig());

        Assert.Equal(RigEdit.Hash(TailRig()), report!.RigHash);
        Assert.False(ModelBuilder.IsStale(mod.Dir, mod.Manifest.Models[0].File, mod.RigOfFile(mod.Manifest.Models[0].File)));

        mod.RemoveModel("Carcharodontosaurus", null);
        var entry = Assert.Single(mod.Manifest.Models);
        Assert.Equal("", entry.File);
        Assert.NotNull(entry.Rig);
    }

    [Fact]
    public void A_skin_rig_without_its_own_model_needs_no_model()
    {
        var (game, ws, install, mod, reader, _) = Setup();
        using var _1 = game;
        var skinId = AddSkin(ws, install, mod, reader);

        Assert.Null(mod.SetRig(install, Index(), SpeciesSkinsReader.Load(ws), reader, "Carcharodontosaurus", skinId, TailRig()));

        Assert.Null(mod.Manifest.Skins[0].Model);
        Assert.NotNull(ModProject.Open(ws, "big-carch").Manifest.Skins[0].Rig);
        Assert.NotNull(mod.RigOf("Carcharodontosaurus", skinId));
    }

    // ---- models left over from before Tyrant removed them itself ----

    /// <summary>A copy of a model's files under another import's name, as Tyrant before 0.2.2 left them when the model was replaced.</summary>
    private static string LeaveOldImport(ModProject mod, string file, string addedText)
    {
        var bytes = File.ReadAllBytes(Path.Combine(mod.Dir, file)).Concat(System.Text.Encoding.ASCII.GetBytes(addedText)).ToArray();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..8].ToLowerInvariant();
        var old = file[..^12] + hash + ".glb";
        File.WriteAllBytes(Path.Combine(mod.Dir, old), bytes);
        File.Copy(Path.Combine(mod.Dir, ModelFiles.Lod(file, 0)), Path.Combine(mod.Dir, ModelFiles.Lod(old, 0)));
        File.WriteAllText(Path.Combine(mod.Dir, ModelFiles.Report(old)), File.ReadAllText(Path.Combine(mod.Dir, ModelFiles.Report(file))).Replace(file, old));
        return old;
    }

    [Fact]
    public void Models_the_mod_no_longer_uses_are_found_with_all_their_files_and_go_to_the_recycle_bin()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var used = mod.Manifest.Models[0].File;
        Assert.Empty(mod.UnusedModels());
        var old = LeaveOldImport(mod, used, " ");
        string[] files = [old, ModelFiles.Lod(old, 0), ModelFiles.Report(old)];

        var unused = Assert.Single(mod.UnusedModels());
        Assert.Equal(old, unused.File);
        Assert.Equal(files.Order(), unused.Files.Order());
        Assert.Equal(files.Sum(f => new FileInfo(Path.Combine(mod.Dir, f)).Length), unused.Bytes);

        var removed = mod.RemoveUnusedModels();

        Assert.Equal(files.Order(), removed.Recycled.Order());
        Assert.Empty(removed.Kept);
        Assert.All(files, f => Assert.False(File.Exists(Path.Combine(mod.Dir, f))));
        Assert.All(new[] { used, ModelFiles.Lod(used, 0), ModelFiles.Report(used) }, f => Assert.True(File.Exists(Path.Combine(mod.Dir, f)), f));
        Assert.Empty(mod.UnusedModels());
    }

    [Fact]
    public void A_model_only_a_skin_uses_is_not_unused()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        var species = SpeciesSkinsReader.Load(ws);
        mod.ReplaceModel(install, Index(), species, reader, glb, "Carcharodontosaurus", null, null);
        mod.AddSkin(ws, install, Index(), reader, species, "Carcharodontosaurus", "Spiked", "1", new SkinTemplateOptions(Male: true, Female: false, Maps: false));
        mod.Manifest.Skins[0].Model = LeaveOldImport(mod, mod.Manifest.Models[0].File, " ");

        Assert.Empty(mod.UnusedModels());
    }

    [Fact]
    public void Files_the_user_put_into_the_models_folder_or_edited_there_are_left_alone()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var models = Path.Combine(mod.Dir, "models");
        File.WriteAllText(Path.Combine(models, "my-work.glb"), "mine");
        File.WriteAllText(Path.Combine(models, "my-work-1a2b3c4d.glb"), "mine, without a report");
        File.AppendAllText(Path.Combine(mod.Dir, LeaveOldImport(mod, mod.Manifest.Models[0].File, " ")), "edited since");

        Assert.Empty(mod.UnusedModels());
    }

    [Fact]
    public void Unused_models_are_found_in_a_mod_that_was_copied_or_unzipped()
    {
        var (game, ws, install, mod, reader, glb) = Setup();
        using var _ = game;
        mod.ReplaceModel(install, Index(), SpeciesSkinsReader.Load(ws), reader, glb, "Carcharodontosaurus", null, null);
        var old = LeaveOldImport(mod, mod.Manifest.Models[0].File, " ");
        File.SetLastWriteTimeUtc(Path.Combine(mod.Dir, old), new DateTime(2026, 11, 6, 0, 0, 0, DateTimeKind.Utc)); // no longer the time in its report

        Assert.Equal(old, Assert.Single(mod.UnusedModels()).File);
    }

    [Fact]
    public void A_mod_without_models_has_no_unused_ones()
    {
        var (game, _, _, mod, _, _) = Setup();
        using var _1 = game;

        Assert.Empty(mod.UnusedModels());
        Assert.Empty(mod.RemoveUnusedModels().Recycled);
    }
}
