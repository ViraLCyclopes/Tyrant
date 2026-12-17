using System.Text;
using Tyrant.Core.Catalog;
using Tyrant.Core.Errors;

namespace Tyrant.Core.Tests;

public class CatalogTests
{
    private const string Guid = "19b2ba2040871f64cac8f8c0c66ca525";
    private const string TexturePath = "Assets/Art/Animals/T_Test_D.png";

    private static string SampleCatalog() => CatalogFixture.Build(
        CatalogFixture.Bundle("StandaloneWindows64/test_assets/t_test_d.png_abc.bundle"),
        new CatalogFixture.Entry(TexturePath, CatalogFixture.AssetProvider, "UnityEngine.Texture2D", [TexturePath, Guid], [0]));

    // Synthetic v2 catalog. The two string keys point to one texture with a shared-prefix path.
    private static byte[] BinarySample(bool cycle = false)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        uint Words(params uint[] words)
        {
            var start = (uint)buffer.Position;
            foreach (var word in words) writer.Write(word);
            return start;
        }
        uint Text(string text, bool wide = false)
        {
            var bytes = (wide ? Encoding.Unicode : Encoding.ASCII).GetBytes(text);
            writer.Write(bytes.Length);
            var start = (uint)buffer.Position;
            writer.Write(bytes);
            return wide ? start | 0x80000000u : start;
        }
        uint TypeName(string name) => Words(0, Text(name));
        uint Key(string value) => Words(TypeName("System.String"), Words(Text(value), '/'));
        Words(0x0de38942, 2, 0, 0, 0, 0, 0, 0);
        var prefix = Words(Text("Assets/Art"), uint.MaxValue);
        var leaf = Words(Text("Animals/T_Test_D.png", true), prefix);
        var path = leaf | 0x40000000u;
        var bundle = Words(0, Text(AddressablesCatalog.RuntimePathToken + "/a.bundle"),
            Text(CatalogFixture.BundleProvider), uint.MaxValue, 0, 0, TypeName(CatalogFixture.BundleType));
        var dependency = Words(4, bundle) + 4;
        var texture = Words(path, path, Text(CatalogFixture.AssetProvider), dependency, 0, 0, TypeName("UnityEngine.Texture2D"));
        var set = Words(4, texture) + 4;
        var table = Words(16, Key(Guid), set, Key(TexturePath), set) + 4;
        buffer.Position = 8;
        writer.Write(table);
        if (cycle)
        {
            buffer.Position = leaf + 4;
            writer.Write(leaf);
        }
        return buffer.ToArray();
    }

    [Fact]
    public void Binary_catalog_joins_keys_and_includes_dependencies_without_keys()
    {
        using var game = new FakeGame();
        var path = Path.Combine(game.Root, "catalog.bin");
        File.WriteAllBytes(path, BinarySample());
        Assert.Equal(path, AddressablesCatalog.PathIn(game.Root));
        var entries = AddressablesCatalog.Load(path).Entries;
        Assert.Equal(2, entries.Count);
        var texture = Assert.Single(entries, e => !e.IsBundle);
        Assert.Equal(TexturePath, texture.InternalId);
        Assert.Equal("Texture2D", texture.ShortResourceType);
        Assert.Contains(Guid, texture.Keys);
        Assert.Contains(TexturePath, texture.Keys);
        Assert.True(entries[Assert.Single(texture.Dependencies)].IsBundle);
    }

    [Fact]
    public void Broken_binary_catalog_is_reported_without_following_invalid_offsets_or_cycles()
    {
        using var game = new FakeGame();
        var path = Path.Combine(game.Root, "catalog.bin");
        var invalidOffset = BinarySample();
        Array.Fill(invalidOffset, byte.MaxValue, 8, 4);
        foreach (var sample in new[] { BinarySample()[..15], invalidOffset, BinarySample(cycle: true), new byte[32] })
        {
            File.WriteAllBytes(path, sample);
            var ex = Assert.Throws<TyrantException>(() => AddressablesCatalog.Load(path));
            Assert.Equal(TyrantErrorCode.CatalogInvalid, ex.Code);
        }
    }

    [Fact]
    public void Parses_entries_keys_and_dependencies()
    {
        var catalog = AddressablesCatalog.Parse(SampleCatalog());

        Assert.Equal(2, catalog.Entries.Count);
        var bundle = catalog.Entries[0];
        var texture = catalog.Entries[1];
        Assert.True(bundle.IsBundle);
        Assert.False(texture.IsBundle);
        Assert.Equal(TexturePath, texture.InternalId);
        Assert.Equal(new[] { Guid, TexturePath }.Order(StringComparer.Ordinal), texture.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { 0 }, texture.Dependencies);
        Assert.Equal("Texture2D", texture.ShortResourceType);
    }

    [Fact]
    public void Bundle_relative_path_strips_runtime_token_and_normalizes_separators()
    {
        Assert.Equal("StandaloneWindows64/a/b.bundle",
            AddressablesCatalog.BundleRelativePath(AddressablesCatalog.RuntimePathToken + @"\StandaloneWindows64\a/b.bundle"));
        Assert.Null(AddressablesCatalog.BundleRelativePath(TexturePath));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"m_InternalIds\":[],\"m_ProviderIds\":[],\"m_resourceTypes\":[],\"m_KeyDataString\":\"\",\"m_BucketDataString\":\"AQAAAA==\",\"m_EntryDataString\":\"\"}")]
    public void Corrupt_catalog_throws_catalog_invalid(string json)
    {
        var ex = Assert.Throws<TyrantException>(() => AddressablesCatalog.Parse(json));
        Assert.Equal(TyrantErrorCode.CatalogInvalid, ex.Code);
    }

    [Fact]
    public void Missing_catalog_file_throws_catalog_invalid()
    {
        var ex = Assert.Throws<TyrantException>(() => AddressablesCatalog.Load(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "catalog.json")));
        Assert.Equal(TyrantErrorCode.CatalogInvalid, ex.Code);
    }

    [Fact]
    public void Reads_each_serialized_object_type()
    {
        Assert.Equal("abc", CatalogBinaryReader.ReadObject([0, 3, 0, 0, 0, (byte)'a', (byte)'b', (byte)'c'], 0));
        Assert.Equal("hi", CatalogBinaryReader.ReadObject([1, 4, 0, 0, 0, (byte)'h', 0, (byte)'i', 0], 0));
        Assert.Equal((ushort)7, CatalogBinaryReader.ReadObject([2, 7, 0], 0));
        Assert.Equal(42u, CatalogBinaryReader.ReadObject([3, 42, 0, 0, 0], 0));
        Assert.Equal(42, CatalogBinaryReader.ReadObject([4, 42, 0, 0, 0], 0));
        Assert.Equal("ff", CatalogBinaryReader.ReadObject([5, 2, (byte)'f', (byte)'f'], 0));

        var json = Encoding.Unicode.GetBytes("{}");
        byte[] jsonObject = [7, 1, (byte)'A', 3, (byte)'C', (byte)'l', (byte)'s', (byte)json.Length, 0, 0, 0, .. json];
        Assert.Equal(new CatalogJsonObject("Cls", "{}"), CatalogBinaryReader.ReadObject(jsonObject, 0));
    }

    [Fact]
    public void Unknown_object_type_throws_FormatException()
    {
        Assert.Throws<FormatException>(() => CatalogBinaryReader.ReadObject([9, 0, 0, 0, 0], 0));
    }
}
