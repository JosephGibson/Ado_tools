using AdoToolkit.Core.Builds;

namespace AdoToolkit.Core.TestRuns;

public sealed class AdoBuildTestFailureSet
{
    public required AdoBuild Build { get; init; }
    public IReadOnlyList<AdoTestRun> Runs { get; init; } = Array.Empty<AdoTestRun>();
    public required AdoBuildTestSummary Summary { get; init; }
    // Oldest first, current build last.
    public IReadOnlyList<AdoBuildTestSummary> History { get; init; } = Array.Empty<AdoBuildTestSummary>();
    public IReadOnlyList<AdoTestFailure> Failures { get; init; } = Array.Empty<AdoTestFailure>();
    public int FailedCount { get; init; }
    public int FlakyCount { get; init; }
    public AdoTestFailureStatus Status { get; init; }
    public IReadOnlyList<AdoDiagnostic> Diagnostics { get; init; } = Array.Empty<AdoDiagnostic>();
    public required DateTimeOffset RetrievedAt { get; init; }
    public required Uri CollectionUri { get; init; }
    // False when the retrieval read no attachment list: no attempt then has an attachment.
    public bool AttachmentsListed { get; init; } = true;
    // The work items of reporting.knownIssues for this collection, read with the bugs, closed ones
    // included; one that could not be read has no title or state. In ID order.
    public IReadOnlyList<AdoTestBug> KnownIssues { get; init; } = Array.Empty<AdoTestBug>();
    // The tests that failed in an earlier build of the history and are not among the failures, with
    // their histories; empty for a set that was not retrieved, such as one made by hand.
    internal IReadOnlyList<HistoryTest> HistoryTests { get; init; } = [];
}
