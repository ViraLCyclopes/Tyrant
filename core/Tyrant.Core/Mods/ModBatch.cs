using Tyrant.Core.Errors;

namespace Tyrant.Core.Mods;

/// <summary>One mod of a batch: Error says why it failed, null when it was done.</summary>
public sealed record ModBatchItem(string Id, string? Error, IReadOnlyList<string> Warnings);

/// <summary>Items: the mods that were done or failed. Stopped: why the batch ended before NotTried (cancelled, the game was started); null when it ran to the end.</summary>
public sealed record ModBatchResult(IReadOnlyList<ModBatchItem> Items, IReadOnlyList<string> NotTried, string? Stopped);

/// <summary>Installs or removes many mods, shared by the app and the CLI: a mod that fails does not stop the others.</summary>
public static class ModBatch
{
    /// <param name="step">Does one mod, given its id and place in the batch (repeated ids count once); returns its warnings.</param>
    public static ModBatchResult Run(IReadOnlyList<string> ids, Func<string, int, IReadOnlyList<string>> step, CancellationToken ct = default)
    {
        var todo = ids.Distinct(StringComparer.Ordinal).ToList();
        var items = new List<ModBatchItem>();
        for (var at = 0; at < todo.Count; at++)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                items.Add(new ModBatchItem(todo[at], null, step(todo[at], at)));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return new ModBatchResult(items, todo.Skip(at).ToList(), "Cancelled.");
            }
            catch (TyrantException ex) when (ex.Code == TyrantErrorCode.GameRunning) // every other mod would fail the same way
            {
                return new ModBatchResult(items, todo.Skip(at).ToList(), ex.Message);
            }
            catch (Exception ex)
            {
                items.Add(new ModBatchItem(todo[at], ex.Message, []));
            }
        }
        return new ModBatchResult(items, [], null);
    }
}
