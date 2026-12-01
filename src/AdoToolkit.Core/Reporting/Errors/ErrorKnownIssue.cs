using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.Errors;

// A work item that names an error: an entry of reporting.knownIssues, or a work item of the set whose
// title or tags hold one of the error's signatures. Bug is null for an entry whose work item the set
// did not read, such as one added to the map after the set was retrieved: it shows as a link.
internal sealed class ErrorKnownIssue
{
    internal required int Id { get; init; }
    internal AdoTestBug? Bug { get; init; }
    // Closed before the build was queued: only from a closing date and a queue time, never from the
    // state alone, which says nothing of an older build.
    internal bool ClosedBeforeBuild { get; init; }
}