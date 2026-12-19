using Tyrant.Framework.Core;

namespace Tyrant.Framework.Tests;

public class RigHooksTests
{
    [Fact]
    public void Edits_go_on_before_the_phase_that_copies_the_bones_into_the_job_tree()
    {
        // December 2026 game: the copy moved into a new OnBeginLateUpdate (LateUpdate -1002), before OnBeforeLateUpdate (-1000).
        Assert.Equal("OnBeginLateUpdate", RigHooks.BeforeCopy(new[] { "OnBeginLateUpdate", "OnBeforeLateUpdate", "OnAfterLateUpdate" }));
        // Older games copy inside OnBeforeLateUpdate.
        Assert.Equal("OnBeforeLateUpdate", RigHooks.BeforeCopy(new[] { "OnBeforeLateUpdate", "OnAfterLateUpdate" }));
        Assert.Null(RigHooks.BeforeCopy(new[] { "OnAfterLateUpdate" }));
    }
}
