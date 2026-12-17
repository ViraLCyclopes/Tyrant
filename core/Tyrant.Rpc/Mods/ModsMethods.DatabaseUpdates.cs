using Tyrant.Core.Dumping;
using Tyrant.Core.Errors;
using Tyrant.Core.Install;
using Tyrant.Core.Mods;
using Tyrant.Framework.Core;
using Tyrant.Rpc.Protocol;

namespace Tyrant.Rpc.Mods;

public sealed record DatabaseCandidate(string Id, string Revision, IReadOnlyList<string> Species);
public sealed record DatabasePreview(IReadOnlyList<DatabaseCandidate> Mods, IReadOnlyList<string> Problems);
public sealed record DatabaseUpdateParams(IReadOnlyDictionary<string, string> Revisions);
public sealed record DatabaseUpdateResult(int Updated, string? BackupDir, IReadOnlyList<string> Problems);

public sealed partial class ModsMethods
{
    private static bool DatabaseProblem(Exception ex) =>
        ex is TyrantException or ManifestException or IOException or UnauthorizedAccessException;

    [RpcMethod("mods.previewDatabaseUpdates")]
    public DatabasePreview PreviewDatabaseUpdates()
    {
        var (ws, _) = session.Current();
        var candidates = new List<DatabaseCandidate>();
        var problems = new List<string>();
        foreach (var id in ModProject.Ids(ws))
        {
            if (!File.Exists(Path.Combine(ModProject.RootOf(ws), id, AnimalDatabaseFile.FileName))) continue;
            try
            {
                var mod = ModProject.Open(ws, id);
                var names = mod.Manifest.Species.Where(s => SpeciesStats.OutdatedSetting(s) != null).Select(s => s.Name).ToList();
                if (names.Count != 0) candidates.Add(new(id, mod.Revision(), names));
            }
            catch (Exception ex) when (DatabaseProblem(ex)) { problems.Add($"{id} - {ex.Message}"); }
        }
        return new(candidates, problems);
    }

    [RpcMethod("mods.updateDatabases")]
    public DatabaseUpdateResult UpdateDatabases(DatabaseUpdateParams p)
    {
        var (ws, install) = session.Current();
        if (!ws.Outputs().TryGetValue(DumpRunner.OutputName, out var stamp) || stamp.Fingerprint != GameFingerprint.Compute(install))
            throw new TyrantException(TyrantErrorCode.DataMissing, "Run a fresh game data dump before updating species databases.");
        var root = Path.Combine(ws.Dir, "backups", "species", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        var problems = new List<string>();
        var templates = new Dictionary<string, SpeciesTemplateStats?>();
        SpeciesTemplateStats? Template(string id) => templates.TryGetValue(id, out var basis)
            ? basis : templates[id] = SpeciesDatabase.Template(ws, id);
        var count = 0;
        foreach (var (id, revision) in p.Revisions)
        {
            try
            {
                if (string.IsNullOrEmpty(revision)) throw new TyrantException(TyrantErrorCode.ModChanged, "Scan again before updating.");
                var mod = ModProject.Open(ws, id, revision);
                count += mod.UpdateOutdatedSpecies(Template, Path.Combine(root, mod.Id));
            }
            catch (Exception ex) when (DatabaseProblem(ex)) { problems.Add($"{id} - {ex.Message}"); }
        }
        session.Log($"Updated {count} species. {problems.Count} mod(s) skipped." + (Directory.Exists(root) ? $" Backups in {root}" : ""));
        return new(count, Directory.Exists(root) ? root : null, problems);
    }
}
