using Tyrant.Core.Assets;
using Tyrant.Core.Blender;
using Tyrant.Core.Install;
using Tyrant.Core.Models;
using Tyrant.Core.Mods;
using Tyrant.Core.Workspaces;
using Tyrant.Framework.Core;

namespace Tyrant.Core.Tests;

public class BlenderServiceTests
{
    private sealed class Link(bool answers) : IBlenderLink
    {
        public List<string> Opened { get; } = [];

        public bool TryOpen(string projectFile)
        {
            Opened.Add(projectFile);
            return answers;
        }
    }

    private sealed class NoSteam : ISteamRootProvider
    {
        public string? GetSteamRoot() => null;
    }

    private static string Temp() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"))).FullName;

    private static (BlenderEnvironment Env, FakeBlenderProcess Process, Link Link, string Exe) Env(bool running, string version = "Blender 5.2.2", string? installed = "0.1.0", string bundled = "0.1.0")
    {
        var programFiles = Temp();
        var dir = Directory.CreateDirectory(Path.Combine(programFiles, "Blender Foundation", "Blender 5.2")).FullName;
        var exe = Path.Combine(dir, "blender.exe");
        File.WriteAllText(exe, "");
        var process = new FakeBlenderProcess();
        process.Versions[exe] = version;
        var appData = Temp();
        if (installed is not null)
        {
            var minor = BlenderLocator.ParseVersion(version)!;
            var addon = Directory.CreateDirectory(Path.Combine(appData, "Blender Foundation", "Blender", $"{minor.Major}.{minor.Minor}", "extensions", "user_default", "tyrant_blender")).FullName;
            File.WriteAllText(Path.Combine(addon, "blender_manifest.toml"), $"version = \"{installed}\"");
        }
        var zip = Path.Combine(Temp(), "tyrant_blender.zip");
        using (var a = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        using (var w = new StreamWriter(a.CreateEntry("blender_manifest.toml").Open())) w.Write($"version = \"{bundled}\"");
        var link = new Link(running);
        var env = new BlenderEnvironment
        {
            Process = process, Link = link, Steam = new NoSteam(), ProgramFiles = programFiles, AppData = appData, AddonZip = zip, TyrantExe = @"C:\T\tyrant.exe",
        };
        return (env, process, link, exe);
    }

    private static Workspace Ws(out FakeGame game)
    {
        game = new FakeGame();
        var ws = Workspace.Create(Path.Combine(Temp(), "ws"), new GameInstall(game.Root, null));
        SkinDumps.Write(ws.DataDir);
        return ws;
    }

    private static (GameInstall Install, AssetIndex Index, IReadOnlyList<SpeciesSkins> Species, FakeAssetReader Reader, PrefabModel Prefab) Game(Workspace ws, FakeGame game)
    {
        var prefab = ModelFixture.Prefab(ModelFixture.Triangle(name: "Carch_LOD0"));
        prefab = prefab with { Renderers = [prefab.Renderers[0] with { Materials = [new MaterialModel("Carch", [])] }] };
        return (new GameInstall(game.Root, null), new AssetIndex { Assets = [.. SkinDumps.Textures, SkinDumps.Prefab] }, SpeciesSkinsReader.Load(ws),
            new FakeAssetReader { PrefabModelToReturn = prefab }, prefab);
    }

    [Fact]
    public void Status_reports_blender_and_the_addon()
    {
        var (env, _, _, exe) = Env(running: false);
        var ws = Ws(out var game);
        using var _ = game;

        var s = new BlenderService(env).Status(ws);

        Assert.True(s.Found);
        Assert.Equal(exe, s.Exe);
        Assert.Equal("5.2.2", s.Version);
        Assert.True(s.Supported);
        Assert.Equal("current", s.Addon);
        Assert.Null(s.Problem);
    }

    [Fact]
    public void Same_version_with_other_files_is_changed_and_open_offers_the_update()
    {
        var (env, _, _, _) = Env(running: false); // installed 0.1.0 = bundled 0.1.0, but an older build of it
        File.WriteAllText(Path.Combine(env.AppData, "Blender Foundation", "Blender", "5.2", "extensions", "user_default", "tyrant_blender", "blender_manifest.toml"),
            "version = \"0.1.0\"\n# an older build");
        var ws = Ws(out var game);
        using var _ = game;

        Assert.Equal("changed", new BlenderService(env).Status(ws).Addon);
        var ex = Assert.Throws<Tyrant.Core.Errors.TyrantException>(() => new BlenderService(env).CheckReady(ws));
        Assert.Contains("Update add-on", ex.Message);
    }

    [Fact]
    public void A_betas_own_addon_is_current_and_open_works()
    {
        var (env, _, _, exe) = Env(running: false, installed: "0.2.6-beta", bundled: "0.2.6-beta");
        var ws = Ws(out var game);
        using var _ = game;

        Assert.Equal("current", new BlenderService(env).Status(ws).Addon);
        Assert.Equal(exe, new BlenderService(env).CheckReady(ws).Exe);
    }

    [Fact]
    public void Blender_4_is_found_but_not_supported()
    {
        var (env, _, _, _) = Env(running: false, version: "Blender 4.5.0");
        var ws = Ws(out var game);
        using var _ = game;

        var s = new BlenderService(env).Status(ws);

        Assert.False(s.Supported);
        Assert.Contains("5.2 or newer", s.Problem);
    }

    [Fact]
    public void Set_path_saves_it_in_the_workspace_and_rejects_non_blender()
    {
        var (env, _, _, exe) = Env(running: false);
        var ws = Ws(out var game);
        using var _ = game;
        var service = new BlenderService(env);

        service.SetPath(ws, exe);
        Assert.Equal(exe, Workspace.Open(ws.Dir).Data.BlenderPath);

        var notBlender = Path.Combine(Temp(), "notepad.exe");
        File.WriteAllText(notBlender, "");
        Assert.Throws<Tyrant.Core.Errors.TyrantException>(() => service.SetPath(ws, notBlender));
        service.SetPath(ws, null);
        Assert.Null(Workspace.Open(ws.Dir).Data.BlenderPath);
    }

    [Fact]
    public void Install_runs_the_extension_installer_and_reports_the_new_state()
    {
        var (env, process, _, _) = Env(running: false, installed: null);
        var ws = Ws(out var game);
        using var _ = game;

        new BlenderService(env).InstallAddon(ws);

        Assert.Contains(process.Runs, r => r.Args.Contains("install-file") && r.Args.Contains(env.AddonZip));
    }

    [Fact]
    public void Open_uses_a_running_blender_else_starts_one()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, _) = Game(ws, game);

        var (envRunning, processRunning, linkRunning, _) = Env(running: true);
        var running = new BlenderService(envRunning).Open(ws, install, index, species, reader, new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false));
        Assert.Equal("running", running.How);
        Assert.Single(linkRunning.Opened);
        Assert.Empty(processRunning.Starts);

        var (envIdle, processIdle, _, exe) = Env(running: false);
        var started = new BlenderService(envIdle).Open(ws, install, index, species, reader, new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false));
        Assert.Equal("started", started.How);
        var start = Assert.Single(processIdle.Starts);
        Assert.Equal(exe, start.Exe);
        Assert.Equal("--python-expr", start.Args[0]);
        Assert.Contains(started.ProjectFile, start.Args[1]);
    }

    [Fact]
    public void Open_without_the_addon_says_how_to_install_it()
    {
        var (env, _, _, _) = Env(running: false, installed: null);
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, _) = Game(ws, game);

        var ex = Assert.Throws<Tyrant.Core.Errors.TyrantException>(() =>
            new BlenderService(env).Open(ws, install, index, species, reader, new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false)));

        Assert.Contains("Install add-on", ex.Message);
        Assert.Contains("tyrant blender install-addon", ex.Message);
    }

    [Fact]
    public void Send_without_a_destination_asks_for_one_and_a_failed_build_reports_errors()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, prefab) = Game(ws, game);
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false), ws, install, index, species, reader, "t.exe");
        var glb = Path.Combine(project.Dir, "send.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);

        var none = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, null, null);
        Assert.False(none.Ok);
        Assert.Contains("Choose where to send it", none.Errors[0]);

        var sent = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, new BlenderDestination("new-carch", "Carcharodontosaurus", null), "New Carch");
        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Single(ModProject.Open(ws, "new-carch").Manifest.Models);
        Assert.Equal("new-carch", BlenderProjectFile.Read(project.ProjectFile).Destination!.Mod);

        var badGlb = Path.Combine(project.Dir, "bad.glb");
        File.WriteAllText(badGlb, "not a glb");
        var failed = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, badGlb, null, null);
        Assert.False(failed.Ok);
        Assert.NotEmpty(failed.Errors);
    }

    [Fact]
    public void Send_to_a_custom_species_identity_replaces_the_model_for_that_identity()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, prefab) = Game(ws, game);
        var mod = ModProject.Create(ws, "pack", null, null);
        var identity = mod.AddSpecies(species, "mirabilis", "Carcharodontosaurus", "Mirabilis", "Tyrantus", "mirabilis").Key("pack");
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest(identity, null, "pack", false, false), ws, install, index,
            ModProject.WithSpecies(species, mod.Manifest), reader, "t.exe");
        var glb = Path.Combine(project.Dir, "send.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);

        var sent = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, null, null);

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Contains(ModProject.Open(ws, "pack").Manifest.Models, m => m.Target == identity);

        var withRig = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, null, null, rig: RigOn("Tail"));
        Assert.True(withRig.Ok, string.Join(" ", withRig.Errors));
    }

    [Fact]
    public void Send_to_a_mod_that_was_deleted_says_so_and_asks_again()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, prefab) = Game(ws, game);
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false), ws, install, index, species, reader, "t.exe");
        var glb = Path.Combine(project.Dir, "send.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);
        Assert.True(BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, new BlenderDestination("new-carch", "Carcharodontosaurus", null), "New Carch").Ok);
        ModProject.Delete(ws, install, "new-carch", removeFromGame: false, new GameMods());

        var gone = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, null, null);

        Assert.False(gone.Ok);
        Assert.Equal("'new-carch' is no longer in this workspace. Send again to choose where it goes.", Assert.Single(gone.Errors));
        Assert.Null(BlenderProjectFile.Read(project.ProjectFile).Destination);
    }

    [Fact]
    public void Send_to_a_skin_that_was_removed_says_so_and_asks_again()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var (install, index, species, reader, prefab) = Game(ws, game);
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false), ws, install, index, species, reader, "t.exe");
        var glb = Path.Combine(project.Dir, "send.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);
        var mod = ModProject.Create(ws, "reds", null, null);
        mod.Manifest.Skins.Add(new SkinEntry { Id = "red", Species = "Carcharodontosaurus", Name = "Red", Male = new() { ["diffuse"] = "skins/red/male_D.png" } });
        mod.Save();
        BlenderProjectFile.Write(project.ProjectFile, BlenderProjectFile.Read(project.ProjectFile) with { Destination = new BlenderDestination("reds", "Carcharodontosaurus", "red") });
        mod.RemoveSkin("red", deleteFiles: false);

        var gone = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb, null, null);

        Assert.False(gone.Ok);
        Assert.Equal("Skin 'red' is no longer in 'reds'. Send again to choose where it goes.", Assert.Single(gone.Errors));
        Assert.Null(BlenderProjectFile.Read(project.ProjectFile).Destination);
    }

    [Fact]
    public void Destinations_list_mods_with_that_species_skins()
    {
        var ws = Ws(out var game);
        using var _ = game;
        ModProject.Create(ws, "mod-a", "Mod A", null);

        var choices = BlenderService.Destinations(ws, "Carcharodontosaurus");

        var a = Assert.Single(choices);
        Assert.Equal("Mod A", a.Name);
        Assert.Empty(a.Skins);
    }

    private static string Png(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        new StbImageWriteSharp.ImageWriter().WritePng(new byte[4 * 4 * 4], 4, 4, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
        return path;
    }

    private static (Workspace Ws, GameInstall Install, AssetIndex Index, IReadOnlyList<SpeciesSkins> Species, FakeAssetReader Reader, string Project, string Glb, FakeGame Game) SendSetup(string? skin = null)
    {
        var ws = Ws(out var game);
        var (install, index, species, reader, prefab) = Game(ws, game);
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest("Carcharodontosaurus", skin, null, false, false), ws, install, index, species, reader, "t.exe");
        var glb = Path.Combine(project.Dir, "send.glb");
        GltfModelWriter.WriteGlb(prefab, prefab.Renderers[0], glb, [new GltfMaterial("Carch")]);
        return (ws, install, index, species, reader, project.ProjectFile, glb, game);
    }

    [Fact]
    public void A_female_shown_writes_the_females_maps_even_on_a_male_only_skin()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var mod = ModProject.Create(s.Ws, "img-mod", "M", null);
        var skin = mod.AddSkin(s.Ws, s.Install, s.Index, s.Reader, s.Species, "Carcharodontosaurus", "Red", "1", new SkinTemplateOptions(true, false, false));
        var png = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images", "diffuse.png"));
        string? maleBefore = skin.Male is { } m && m.TryGetValue("diffuse", out var f) ? File.ReadAllText(Path.Combine(mod.Dir, f)) : null;

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("img-mod", "Carcharodontosaurus", skin.Id), null, [new BlenderImage("diffuse", png)], "female");

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Equal(["diffuse"], sent.Images);
        Assert.Equal("skin maps (female)", sent.ImagesTo); // the game never lends a male's maps to a female
        var saved = ModProject.Open(s.Ws, "img-mod").Skin(skin.Id);
        Assert.True(File.Exists(Path.Combine(ModProject.Open(s.Ws, "img-mod").Dir, saved.Female!["diffuse"])));
        string? maleAfter = saved.Male is { } after && after.TryGetValue("diffuse", out var g) ? File.ReadAllText(Path.Combine(mod.Dir, g)) : null;
        Assert.Equal(maleBefore, maleAfter); // the male's map is left as it was
    }

    [Fact]
    public void A_skin_with_her_own_maps_gets_the_females_images()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var mod = ModProject.Create(s.Ws, "img-mod", "M", null);
        var skin = mod.AddSkin(s.Ws, s.Install, s.Index, s.Reader, s.Species, "Carcharodontosaurus", "Red", "1", new SkinTemplateOptions(true, true, false));
        var own = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "own.png"));
        mod.SetSkinFile(skin.Id, "female", "diffuse", own);
        var png = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images", "extra.png"));

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("img-mod", "Carcharodontosaurus", skin.Id), null, [new BlenderImage("extra", png)], "female");

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Equal("skin maps (female)", sent.ImagesTo);
        Assert.True(ModProject.Open(s.Ws, "img-mod").Skin(skin.Id).Female!.ContainsKey("extra"));
    }

    [Fact]
    public void A_species_model_destination_turns_images_into_texture_replacements_of_the_skin_it_was_opened_from()
    {
        var s = SendSetup("Alt 1");
        using var _ = s.Game;
        var dir = Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images");
        BlenderImage[] images = [new("diffuse", Png(Path.Combine(dir, "diffuse.png"))), new("normal", Png(Path.Combine(dir, "normal.png"))),
            new("fur", Png(Path.Combine(dir, "fur.png")))];

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("img-mod", "Carcharodontosaurus", null), "M", images, "female");

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Equal(["diffuse", "normal"], sent.Images);
        Assert.Equal("texture replacements", sent.ImagesTo);
        Assert.Equal(["T_carch_alt1_female_D", "T_carch_N"], ModProject.Open(s.Ws, "img-mod").Manifest.Replace.Select(r => r.Texture).Order().ToArray());
        Assert.Contains(sent.Warnings, w => w.Contains("normal") && w.Contains("both sexes"));
        Assert.Contains(sent.Warnings, w => w.Contains("'fur'") && w.Contains("no game texture"));
    }

    [Fact]
    public void A_refused_model_writes_no_images()
    {
        var s = SendSetup();
        using var _ = s.Game;
        ModProject.Create(s.Ws, "img-mod", "M", null);
        var bad = Path.Combine(Path.GetDirectoryName(s.Project)!, "bad.glb");
        File.WriteAllText(bad, "not a glb");
        var png = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images", "diffuse.png"));

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, bad,
            new BlenderDestination("img-mod", "Carcharodontosaurus", null), null, [new BlenderImage("diffuse", png)], "male");

        Assert.False(sent.Ok);
        Assert.Empty(ModProject.Open(s.Ws, "img-mod").Manifest.Replace);
        Assert.Empty(sent.Images);
    }

    [Fact]
    public void An_image_the_mod_already_holds_is_not_written_again_and_a_recreated_mod_gets_it_again()
    {
        var s = SendSetup("Alt 1");
        using var _ = s.Game;
        var png = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images", "diffuse.png"));
        BlenderImage[] images = [new("diffuse", png)];
        var species = new BlenderDestination("img-mod", "Carcharodontosaurus", null);

        var first = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, species, "M", images, "male");
        var again = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, species, null, images, "male");

        Assert.Equal(["diffuse"], first.Images);
        Assert.Empty(again.Images); // the same picture is already in the mod
        Assert.Null(again.ImagesTo);

        Directory.Delete(ModProject.Open(s.Ws, "img-mod").Dir, true);
        var recreated = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, species, "M", images, "male");
        Assert.Equal(["diffuse"], recreated.Images); // nothing in Blender remembers it: the mod decides
    }

    [Fact]
    public void A_skin_map_the_mod_already_holds_is_not_written_again()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var mod = ModProject.Create(s.Ws, "img-mod", "M", null);
        var skin = mod.AddSkin(s.Ws, s.Install, s.Index, s.Reader, s.Species, "Carcharodontosaurus", "Red", "1", new SkinTemplateOptions(true, false, false));
        var png = Png(Path.Combine(Path.GetDirectoryName(s.Project)!, "send-images", "extra.png"));
        var destination = new BlenderDestination("img-mod", "Carcharodontosaurus", skin.Id);

        BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null, [new BlenderImage("extra", png)], "male");
        var again = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null, [new BlenderImage("extra", png)], "male");

        Assert.Empty(again.Images);
    }

    [Fact]
    public void Without_blender_the_converter_says_fbx_needs_blender()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var env = new BlenderEnvironment { Process = new FakeBlenderProcess(), Link = new Link(false), Steam = new NoSteam(), ProgramFiles = Temp(), AppData = Temp() };

        var ex = Assert.Throws<Tyrant.Core.Errors.TyrantException>(() => new BlenderService(env).Converter(ws));

        Assert.Equal(Tyrant.Core.Errors.TyrantErrorCode.BlenderMissing, ex.Code);
        Assert.StartsWith("FBX needs Blender", ex.Message);
        Assert.Contains("tyrant blender set-path", ex.Message);
    }

    private static Dictionary<string, Tyrant.Framework.Core.RigOffset> RigOn(string bone) => new()
    {
        [bone] = new Tyrant.Framework.Core.RigOffset
        {
            Move = new Tyrant.Framework.Core.RigVector3(0, 0, -0.5f), Rotate = Tyrant.Framework.Core.RigQuaternion.Identity, Scale = Tyrant.Framework.Core.RigVector3.One,
        },
    };

    private static (ModProject Mod, string Skin) RigMod((Workspace Ws, GameInstall Install, AssetIndex Index, IReadOnlyList<SpeciesSkins> Species, FakeAssetReader Reader, string Project, string Glb, FakeGame Game) s)
    {
        var mod = ModProject.Create(s.Ws, "rig-mod", "R", null);
        var skin = mod.AddSkin(s.Ws, s.Install, s.Index, s.Reader, s.Species, "Carcharodontosaurus", "Long", "1", new SkinTemplateOptions(true, false, false));
        return (mod, skin.Id);
    }

    [Fact]
    public void Send_with_a_rig_records_it_on_the_skin_and_builds_the_model_for_it()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var (_, skin) = RigMod(s);

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("rig-mod", "Carcharodontosaurus", skin), null, rig: RigOn("Tail"));

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        var saved = ModProject.Open(s.Ws, "rig-mod");
        Assert.Equal(-0.5f, saved.Skin(skin).Rig!["Tail"].Move.Z);
        using var stream = File.OpenRead(Path.Combine(saved.Dir, ModelFiles.Lod(saved.Skin(skin).Model!, 0)));
        Assert.NotEmpty(TMesh.Read(stream).BindPoses);
    }

    [Fact]
    public void Send_without_a_rig_keeps_the_destinations_rig_edit_whatever_the_models_bones_say()
    {
        var ws = Ws(out var game);
        using var _ = game;
        var prefab = RigFixture.Game();
        prefab = prefab with { Renderers = [prefab.Renderers[0] with { Materials = [new MaterialModel("Quad_LOD0", [])] }] };
        var (install, index, species) = (new GameInstall(game.Root, null), new AssetIndex { Assets = [.. SkinDumps.Textures, SkinDumps.Prefab] }, SpeciesSkinsReader.Load(ws));
        var reader = new FakeAssetReader { PrefabModelToReturn = prefab };
        var project = BlenderProjectWriter.Write(new BlenderOpenRequest("Carcharodontosaurus", null, null, false, false), ws, install, index, species, reader, "t.exe");
        var mod = ModProject.Create(ws, "rig-mod", "R", null);
        mod.SetRig(install, index, species, reader, "Carcharodontosaurus", null, RigFixture.Rig(RigFixture.Turn("Head", System.Numerics.Vector3.UnitX, 30)));
        var current = Tyrant.Framework.Core.RigEdit.Hash(ModProject.Open(ws, "rig-mod").RigOf("Carcharodontosaurus", null));
        // A send.glb whose bones carry another rig edit (as an add-on older than --rig would send it).
        var glb = Path.Combine(project.Dir, "send.glb");
        File.Copy(RigFixture.Export(prefab, RigFixture.R()), glb, overwrite: true);

        var sent = BlenderService.Send(ws, install, index, species, reader, project.ProjectFile, glb,
            new BlenderDestination("rig-mod", "Carcharodontosaurus", null), null);

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Equal(current, Tyrant.Framework.Core.RigEdit.Hash(ModProject.Open(ws, "rig-mod").RigOf("Carcharodontosaurus", null)));
    }

    [Fact]
    public void Send_with_an_empty_rig_clears_the_destinations_rig()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var (_, skin) = RigMod(s);
        var destination = new BlenderDestination("rig-mod", "Carcharodontosaurus", skin);
        BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null, rig: RigOn("Tail"));

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null,
            rig: new Dictionary<string, Tyrant.Framework.Core.RigOffset>());

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Null(ModProject.Open(s.Ws, "rig-mod").Skin(skin).Rig);
    }

    [Fact]
    public void Send_rig_only_keeps_the_games_mesh_and_says_it_stretches()
    {
        var s = SendSetup();
        using var _ = s.Game;
        var (_, skin) = RigMod(s);
        var destination = new BlenderDestination("rig-mod", "Carcharodontosaurus", skin);
        BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null, rig: RigOn("Tail"));

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb, destination, null, rig: RigOn("Tail"), rigOnly: true);

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        Assert.Empty(sent.LodVertices);
        Assert.Contains(sent.Warnings, w => w.Contains("no model of its own"));
        var saved = ModProject.Open(s.Ws, "rig-mod").Skin(skin);
        Assert.Null(saved.Model);
        Assert.NotNull(saved.Rig);
    }

    [Fact]
    public void Send_rig_only_to_the_species_makes_a_rig_entry_without_a_model()
    {
        var s = SendSetup();
        using var _ = s.Game;
        RigMod(s);

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("rig-mod", "Carcharodontosaurus", null), null, rig: RigOn("Tail"), rigOnly: true);

        Assert.True(sent.Ok, string.Join(" ", sent.Errors));
        var entry = Assert.Single(ModProject.Open(s.Ws, "rig-mod").Manifest.Models);
        Assert.Equal("", entry.File);
        Assert.NotNull(entry.Rig);
    }

    [SkippableTheory]
    [InlineData("Tail.099", "not in the species' skeleton")]
    [InlineData("Hip", "growth")]
    public void Send_refuses_a_rig_the_game_cannot_wear_and_leaves_the_mod_alone(string bone, string reason)
    {
        Skip.If(bone == "Hip" && Tyrant.Core.Rigging.RigLimits.GrowthBonesSupported, "growth bones are supported");
        var s = SendSetup();
        using var _ = s.Game;
        var (mod, skin) = RigMod(s);
        var before = File.ReadAllText(Path.Combine(mod.Dir, ModManifest.FileName));

        var sent = BlenderService.Send(s.Ws, s.Install, s.Index, s.Species, s.Reader, s.Project, s.Glb,
            new BlenderDestination("rig-mod", "Carcharodontosaurus", skin), null, rig: RigOn(bone));

        Assert.False(sent.Ok);
        Assert.Contains(sent.Errors, e => e.Contains(bone) && e.Contains(reason));
        Assert.Equal(before, File.ReadAllText(Path.Combine(mod.Dir, ModManifest.FileName)));
    }
}
