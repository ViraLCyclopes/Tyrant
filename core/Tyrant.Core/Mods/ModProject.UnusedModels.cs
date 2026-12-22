using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Tyrant.Core.ModelReplacements;

namespace Tyrant.Core.Mods;

/// <summary>A model that was added to the mod and is no longer used: its .glb, and every file it has (levels of detail and report too).</summary>
public sealed record UnusedModel(string File, IReadOnlyList<string> Files, long Bytes);

public sealed partial class ModProject
{
    /// <summary>What ReplaceModel names its copies: the species (and skin), then the first 8 hex digits of the file's SHA-256.</summary>
    [GeneratedRegex(@"-(?<hash>[0-9a-f]{8})\.glb$", RegexOptions.CultureInvariant)]
    private static partial Regex AddedModelName();

    /// <summary>
    /// The models this mod no longer uses. Tyrant removes a replaced model itself since 0.2.2; before, every import stayed in
    /// models/ and went along to the game's folder. Only copies Tyrant made: a file without Tyrant's name and report, or
    /// edited since, may be the user's only one and is not listed.
    /// </summary>
    public IReadOnlyList<UnusedModel> UnusedModels()
    {
        var folder = Path.Combine(Dir, ModelsFolder);
        if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return [];
        var named = StillNamed();
        var unused = new List<UnusedModel>();
        foreach (var path in Directory.EnumerateFiles(folder, "*.glb").Order(StringComparer.OrdinalIgnoreCase))
        {
            var file = $"{ModelsFolder}/{Path.GetFileName(path)}";
            if (named.Contains(Normal(file)) || !IsTyrantsCopy(path, file)) continue;
            var files = ModSharing.ModelFilesOf(this, file).Where(f => File.Exists(Path.Combine(Dir, f)) && !named.Contains(Normal(f))).ToList();
            unused.Add(new UnusedModel(file, files, files.Sum(f => new FileInfo(Path.Combine(Dir, f)).Length)));
        }
        return unused;
    }

    /// <summary>Sends every unused model (<see cref="UnusedModels"/>) to the Recycle Bin; returns what went and what stayed (with why).</summary>
    public RemovedFiles RemoveUnusedModels()
    {
        var removed = new List<string>();
        var kept = new List<string>();
        RecycleUnused(UnusedModels().SelectMany(m => m.Files), removed, kept);
        return new RemovedFiles(removed, kept);
    }

    private bool IsTyrantsCopy(string path, string file)
    {
        if (AddedModelName().Match(file) is not { Success: true } name) return false;
        if (ModelBuilder.ReadReport(Dir, file) is not { } report || report.Source != file || report.Lods is null) return false;
        if (report.Stamp == ModelBuilder.Stamp(path)) return true; // unchanged since it was built
        try
        {
            using var stream = File.OpenRead(path); // a copied or unzipped mod has other file times
            return Convert.ToHexString(SHA256.HashData(stream)).StartsWith(name.Groups["hash"].Value, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
