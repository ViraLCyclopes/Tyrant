using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class MaterialFoldersLightingTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tyrant-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void WriteFile(string dir, string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, relative))!);
        File.WriteAllText(Path.Combine(dir, relative), text);
    }

    private static ModManifest Manifest() => ModManifest.Parse(
        "{ \"format\": 1, \"id\": \"mod-id\", \"skins\": [ { \"id\": \"red\", \"species\": \"Titanoboa\", \"male\": { \"diffuse\": \"a.png\" } } ] }");

    private static readonly MaterialOwner SkinOwner = new(MaterialOwnerKind.Skin, "red", null, null);
    private static readonly MaterialOwner SpeciesOwner = new(MaterialOwnerKind.Species, null, "Titanoboa", null);

    private static LightingSettings Glow() => new() { From = new LightingStart { Profile = "AnimalLighting_Skin" }, Translucency = 0.7f };

    private static Dictionary<string, MaterialOverride> Shine() => new(StringComparer.Ordinal)
    {
        ["Body"] = new MaterialOverride { Iridescence = new IridescenceSettings { Strength = new VariantNumbers { Normal = 0.5f } } },
    };

    private static string FileOf(string dir, MaterialOwner owner) =>
        Path.Combine(dir, MaterialFolders.FolderOf(owner).Replace('/', Path.DirectorySeparatorChar), MaterialFolders.FileName);

    [Fact]
    public void Load_reads_lighting_for_skin_species_and_vanilla_skin()
    {
        var dir = TempDir();
        WriteFile(dir, "materials/skins/red/materials.json", "{ \"format\": 1, \"lighting\": \"species\", \"materials\": {} }");
        WriteFile(dir, "materials/species/Titanoboa/materials.json", "{ \"format\": 1, \"species\": \"Titanoboa\", \"lighting\": { \"translucency\": 0.5 }, \"materials\": {} }");
        WriteFile(dir, "materials/vanilla-skins/Titanoboa-Albino/materials.json",
            "{ \"format\": 1, \"species\": \"Titanoboa\", \"skin\": \"Albino\", \"lighting\": { \"from\": \"none\" }, \"materials\": {} }");
        var manifest = Manifest();
        var problems = new List<string>();
        MaterialFolders.Load(manifest, dir, problems);
        Assert.Empty(problems);
        Assert.True(manifest.Skins[0].Lighting!.SameAsSpecies);
        Assert.Equal(0.5f, manifest.SpeciesLighting["titanoboa"].Translucency);
        Assert.True(manifest.VanillaSkinLighting["Titanoboa/Albino"].From!.None);
    }

    [Fact]
    public void Load_reads_a_lighting_only_file()
    {
        var dir = TempDir();
        WriteFile(dir, "materials/species/Titanoboa/materials.json", "{ \"format\": 1, \"species\": \"Titanoboa\", \"lighting\": { \"furSheen\": 0.3 } }");
        var manifest = Manifest();
        MaterialFolders.Load(manifest, dir, new List<string>());
        Assert.Equal(0.3f, manifest.SpeciesLighting["Titanoboa"].FurSheen);
        Assert.False(manifest.SpeciesMaterials.ContainsKey("Titanoboa"));
        Assert.Equal(0.3f, MaterialFolders.LightingOf(manifest, SpeciesOwner)!.FurSheen);
    }

    [Fact]
    public void Save_writes_owners_with_only_lighting_and_round_trips()
    {
        var dir = TempDir();
        var saved = Manifest();
        saved.Skins[0].Lighting = Glow();
        saved.SpeciesLighting["Titanoboa"] = new LightingSettings { SheenIntensity = 4 };
        saved.VanillaSkinLighting["Titanoboa/Albino"] = new LightingSettings { From = new LightingStart { Species = "Spinosaurus" } };
        MaterialFolders.Save(saved, dir);

        var loaded = Manifest();
        var problems = new List<string>();
        MaterialFolders.Load(loaded, dir, problems);
        Assert.Empty(problems);
        Assert.Equal(0.7f, loaded.Skins[0].Lighting!.Translucency);
        Assert.Equal(4f, loaded.SpeciesLighting["Titanoboa"].SheenIntensity);
        Assert.Equal("Spinosaurus", loaded.VanillaSkinLighting["Titanoboa/Albino"].From!.Species);
    }

    [Fact]
    public void Save_deletes_a_file_once_its_owner_has_no_lighting_and_no_materials()
    {
        var dir = TempDir();
        var manifest = Manifest();
        manifest.SpeciesLighting["Titanoboa"] = Glow();
        MaterialFolders.Save(manifest, dir);
        Assert.True(File.Exists(FileOf(dir, SpeciesOwner)));
        manifest.SpeciesLighting.Clear();
        MaterialFolders.Save(manifest, dir);
        Assert.False(File.Exists(FileOf(dir, SpeciesOwner)));
    }

    [Fact]
    public void SaveOwner_materials_only_keeps_existing_lighting()
    {
        var dir = TempDir();
        MaterialFolders.SaveOwnerLighting(dir, SkinOwner, Glow());
        MaterialFolders.SaveOwner(dir, SkinOwner, Shine());

        var loaded = Manifest();
        MaterialFolders.Load(loaded, dir, new List<string>());
        Assert.Equal(0.7f, loaded.Skins[0].Lighting!.Translucency);
        Assert.True(loaded.Skins[0].Materials!.ContainsKey("Body"));
    }

    [Fact]
    public void SaveOwner_clearing_last_material_keeps_file_with_lighting()
    {
        var dir = TempDir();
        MaterialFolders.SaveOwner(dir, SkinOwner, Shine());
        MaterialFolders.SaveOwnerLighting(dir, SkinOwner, Glow());
        MaterialFolders.SaveOwner(dir, SkinOwner, new Dictionary<string, MaterialOverride>(StringComparer.Ordinal) { ["Body"] = new MaterialOverride() });

        Assert.True(File.Exists(FileOf(dir, SkinOwner)));
        var loaded = Manifest();
        MaterialFolders.Load(loaded, dir, new List<string>());
        Assert.Equal(0.7f, loaded.Skins[0].Lighting!.Translucency);
        Assert.True(loaded.Skins[0].Materials == null || loaded.Skins[0].Materials!.Count == 0);
    }

    [Fact]
    public void SaveOwnerLighting_keeps_materials_and_null_deletes_only_when_nothing_left()
    {
        var dir = TempDir();
        MaterialFolders.SaveOwner(dir, SkinOwner, Shine());
        MaterialFolders.SaveOwnerLighting(dir, SkinOwner, Glow());
        MaterialFolders.SaveOwnerLighting(dir, SkinOwner, null);
        var loaded = Manifest();
        MaterialFolders.Load(loaded, dir, new List<string>());
        Assert.Null(loaded.Skins[0].Lighting);
        Assert.True(loaded.Skins[0].Materials!.ContainsKey("Body"));

        MaterialFolders.SaveOwner(dir, SkinOwner, null);
        Assert.False(File.Exists(FileOf(dir, SkinOwner)));

        MaterialFolders.SaveOwnerLighting(dir, SpeciesOwner, Glow());
        Assert.True(File.Exists(FileOf(dir, SpeciesOwner)));
        MaterialFolders.SaveOwnerLighting(dir, SpeciesOwner, new LightingSettings());
        Assert.False(File.Exists(FileOf(dir, SpeciesOwner)));
    }

    [Fact]
    public void Species_level_file_refuses_same_as_species()
    {
        var dir = TempDir();
        WriteFile(dir, "materials/species/Titanoboa/materials.json", "{ \"format\": 1, \"species\": \"Titanoboa\", \"lighting\": \"species\" }");
        WriteFile(dir, "materials/skins/red/materials.json", "{ \"format\": 1, \"lighting\": { \"translucency\": 0.2 } }");
        var manifest = Manifest();
        var problems = new List<string>();
        MaterialFolders.Load(manifest, dir, problems);
        Assert.Single(problems);
        Assert.Contains("Same as species", problems[0]);
        Assert.Equal(0.2f, manifest.Skins[0].Lighting!.Translucency);
    }
}
