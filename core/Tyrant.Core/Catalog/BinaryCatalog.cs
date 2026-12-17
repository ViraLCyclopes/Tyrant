using System.Buffers.Binary;
using System.Text;

namespace Tyrant.Core.Catalog;

/// <summary>Addressables BinaryStorageBuffer v2. Read metadata only, without resolving or loading game types.</summary>
internal sealed class BinaryCatalog(byte[] bytes)
{
    private const uint None = uint.MaxValue;
    private const uint Linked = 0x40000000;
    private const uint Unicode = 0x80000000;
    private const uint Offset = 0x3fffffff;

    private ReadOnlySpan<byte> Slice(uint start, uint length)
    {
        if ((ulong)start + length > (uint)bytes.Length) throw new FormatException("Catalog offset outside the file.");
        return bytes.AsSpan((int)start, (int)length);
    }

    private uint Word(uint start) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(start, 4));

    // The byte count is immediately before the first array element, including for strings.
    private uint Length(uint start, uint stride)
    {
        if (start < 4) throw new FormatException("Missing array length.");
        var length = Word(start - 4);
        if (length % stride != 0) throw new FormatException("Misaligned catalog array.");
        Slice(start, length);
        return length;
    }

    private string Part(uint id)
    {
        var start = id & Offset;
        var wide = (id & Unicode) != 0;
        var data = Slice(start, Length(start, wide ? 2u : 1u));
        return (wide ? Encoding.Unicode : Encoding.ASCII).GetString(data);
    }

    private string Text(uint id, char separator)
    {
        if (id == None) throw new FormatException("Missing catalog string.");
        if ((id & Linked) == 0) return Part(id);
        // Paths and qualified names share prefixes. Each node points back to its parent.
        var parts = new List<string>();
        while (id != None)
        {
            if (parts.Count >= 1024) throw new FormatException("Cyclic or excessively deep catalog path.");
            var node = id & Offset;
            parts.Add(Part(Word(node)));
            id = Word(node + 4);
        }
        parts.Reverse();
        return string.Join(separator, parts);
    }

    private string ClassName(uint type)
    {
        Slice(type, 8);
        return Text(Word(type + 4), '.');
    }

    private string? Key(uint key)
    {
        Slice(key, 8);
        if (ClassName(Word(key)) != "System.String") return null;
        var value = Word(key + 4);
        Slice(value, 6);
        var separator = (char)BinaryPrimitives.ReadUInt16LittleEndian(Slice(value + 4, 2));
        return Text(Word(value), separator);
    }

    public IReadOnlyList<CatalogEntry> Read()
    {
        Slice(0, 32);
        // Unity Mono hash of ContentCatalogData, then the binary format version.
        if (Word(0) != 0x0de38942 || Word(4) != 2) throw new FormatException("Unsupported binary catalog header or version.");
        var indices = new Dictionary<uint, int>();
        var locations = new List<(uint Offset, List<string> Keys)>();
        int Index(uint location)
        {
            if (indices.TryGetValue(location, out var index)) return index;
            Slice(location, 28);
            index = locations.Count;
            indices.Add(location, index);
            locations.Add((location, []));
            return index;
        }

        var keys = Word(8);
        var end = keys + Length(keys, 8);
        for (var pos = keys; pos < end; pos += 8)
        {
            var key = Key(Word(pos));
            var set = Word(pos + 4);
            var limit = set + Length(set, 4);
            for (var i = set; i < limit; i += 4)
            {
                var index = Index(Word(i));
                if (key != null) locations[index].Keys.Add(key);
            }
        }

        var entries = new List<CatalogEntry>(locations.Count);
        for (var i = 0; i < locations.Count; i++)
        {
            var (loc, aliases) = locations[i];
            var deps = new List<int>();
            var set = Word(loc + 12);
            if (set != None)
            {
                var limit = set + Length(set, 4);
                for (var j = set; j < limit; j += 4) deps.Add(Index(Word(j)));
            }
            entries.Add(new CatalogEntry(i, Text(Word(loc + 4), '/'), Text(Word(loc + 8), '.'),
                ClassName(Word(loc + 24)), aliases, deps));
        }
        return entries;
    }
}
