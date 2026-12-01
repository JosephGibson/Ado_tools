namespace AdoToolkit.Core.TestRuns;

// A test that failed with a listed message in an earlier build of the history and is not among the
// failures of this one, with the history of its errors: an error that this build fixed has no test
// among the failures, so only these tell it.
internal sealed class HistoryTest
{
    internal required string Name { get; init; }
    internal string? Storage { get; init; }
    // Oldest first, current build last, as a failure's History: the current build's outcome says
    // whether the test passed, did not run, or failed past the failure limit.
    internal required IReadOnlyList<AdoTestHistoryEntry> History { get; init; }
}
