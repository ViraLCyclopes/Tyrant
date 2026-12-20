using Tyrant.Core.Errors;
using Tyrant.Core.Mods;

namespace Tyrant.Core.Tests;

public class ModBatchTests
{
    [Fact]
    public void A_failing_mod_does_not_stop_the_others()
    {
        var r = ModBatch.Run(["a", "b", "c"], (id, _) => id == "b" ? throw new TyrantException(TyrantErrorCode.ModInvalid, "broken") : ["w-" + id]);

        Assert.Equal([("a", null), ("b", "broken"), ("c", null)], r.Items.Select(i => (i.Id, i.Error)));
        Assert.Equal(["w-c"], r.Items[2].Warnings);
        Assert.Empty(r.NotTried);
        Assert.Null(r.Stopped);
    }

    [Fact]
    public void A_file_that_cannot_be_read_or_deleted_fails_only_its_mod()
    {
        var r = ModBatch.Run(["a", "b"], (id, _) => id == "a" ? throw new IOException("in use") : []);

        Assert.Equal([("a", "in use"), ("b", null)], r.Items.Select(i => (i.Id, i.Error)));
    }

    [Fact]
    public void A_running_game_stops_the_batch()
    {
        var r = ModBatch.Run(["a", "b", "c"], (id, _) => id == "b" ? throw new TyrantException(TyrantErrorCode.GameRunning, "close the game") : []);

        Assert.Equal(["a"], r.Items.Select(i => i.Id));
        Assert.Equal(["b", "c"], r.NotTried);
        Assert.Equal("close the game", r.Stopped);
    }

    [Fact]
    public void Cancelling_keeps_what_was_done()
    {
        using var cts = new CancellationTokenSource();
        var r = ModBatch.Run(["a", "b", "c"], (id, _) =>
        {
            if (id == "b") cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
            return [];
        }, cts.Token);

        Assert.Equal(["a"], r.Items.Select(i => i.Id));
        Assert.Equal(["b", "c"], r.NotTried);
        Assert.Equal("Cancelled.", r.Stopped);
    }

    [Fact]
    public void Cancelling_between_two_mods_does_not_start_the_next()
    {
        using var cts = new CancellationTokenSource();
        var r = ModBatch.Run(["a", "b"], (_, _) => { cts.Cancel(); return []; }, cts.Token);

        Assert.Equal(["a"], r.Items.Select(i => i.Id));
        Assert.Equal(["b"], r.NotTried);
        Assert.Equal("Cancelled.", r.Stopped);
    }

    [Fact]
    public void A_repeated_id_runs_once()
    {
        var ran = new List<(string, int)>();
        ModBatch.Run(["a", "b", "a"], (id, at) => { ran.Add((id, at)); return []; });

        Assert.Equal([("a", 0), ("b", 1)], ran);
    }
}
