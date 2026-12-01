using AdoToolkit.Core.Configuration;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.Errors;

// What the trend and the known issues of a report's errors are read from, beside its tests.
internal sealed class ErrorTriageInput
{
    internal static ErrorTriageInput None { get; } = new();

    // The builds of the history, oldest first, the current build last (AdoBuildTestFailureSet.History).
    internal IReadOnlyList<AdoBuildTestSummary> Builds { get; init; } = [];
    // The tests that failed in an earlier build and do not fail in this one, with their histories.
    internal IReadOnlyList<HistoryTest> HistoryTests { get; init; } = [];
    // The entries of reporting.knownIssues of the set's collection.
    internal IReadOnlyList<KnownIssueOptions> KnownIssues { get; init; } = [];
    // Every work item that the set holds: the bugs of its tests, and the work items of the map.
    internal IReadOnlyList<AdoTestBug> WorkItems { get; init; } = [];
    // When the build was queued, which a closing date is compared with.
    internal DateTimeOffset? QueueTime { get; init; }
}