namespace AdoToolkit.Core.Reporting.Errors;

// An error of earlier builds of the history that this build is known to be without: each of its
// tests that ran in this build passed, or failed with errors that the report shows.
internal sealed class EarlierError
{
    // The form of its latest listed start, read as the attempts are.
    internal required ErrorSignature Form { get; init; }
    // That start, as the listing sent it.
    internal required string Start { get; init; }
    // Fixed, or Flaky when it came and went before this build.
    internal required ErrorTrend Trend { get; init; }
    // The tests that had it, by name and storage, in name order.
    internal required IReadOnlyList<(string Name, string? Storage)> Tests { get; init; }
    // The listing gave no frame for a form that only a frame tells apart: the error is its text, and
    // two places with that text are one error here.
    internal bool ListedByText { get; init; }
    internal IReadOnlyList<ErrorKnownIssue> KnownIssues { get; init; } = [];
    internal string Signature => Form.Id;
}