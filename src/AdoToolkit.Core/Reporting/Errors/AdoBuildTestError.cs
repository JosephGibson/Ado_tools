using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.Errors;

// One error of a build's failed tests, as By error groups them, or an error of earlier builds of the
// history that the build is known to be without: its signatures, the tests that had it, the work
// items that name it and its trend over the builds of the history.
public sealed class AdoBuildTestError
{
    // The build whose failed tests were read.
    public required int BuildId { get; init; }
    public required string BuildNumber { get; init; }
    // The first of Signatures in ordinal order.
    public required string Signature { get; init; }
    // One per wording of the error: two when the English and French wordings were joined.
    public required IReadOnlyList<string> Signatures { get; init; }
    public AdoErrorKind Kind { get; init; }
    // The rule that named the error: a built-in rule by its ID, a rule of reporting.errorRules by its
    // name; null when no rule did.
    public string? Rule { get; init; }
    public string? ExceptionType { get; init; }
    // The whole message of the latest attempt of the first test that had the error; for an error of
    // earlier builds, the start of the message that the latest listing gave.
    public string? Message { get; init; }
    // The tests that had the error in a failed attempt, and those whose primary error it is; for an
    // error of earlier builds, the tests that had it then, and no primary test.
    public int TestCount { get; init; }
    public int PrimaryTestCount { get; init; }
    // The full names of those tests, the tests whose primary error it is first.
    public IReadOnlyList<string> Tests { get; init; } = [];
    public AdoKnownIssueStatus KnownIssueStatus { get; init; }
    // Known: the work items that name the error; Tracked: the open bugs of its tests, the bug that
    // tracks most of them first; None: empty. A work item that the set did not read has its Id and
    // WebUrl only.
    public IReadOnlyList<AdoTestBug> KnownIssues { get; init; } = [];
    public AdoErrorTrend Trend { get; init; }
    // The IDs of the builds of the history where the error was seen first and last.
    public int? FirstSeenBuild { get; init; }
    public int? LastSeenBuild { get; init; }
    // One entry per build of the history, oldest first, the current build last; empty when the
    // history holds no earlier build.
    public IReadOnlyList<AdoBuildTestErrorHistoryEntry> History { get; init; } = [];
    public required string TeamProject { get; init; }
    public required Uri CollectionUri { get; init; }
}