using AdoToolkit.Core.Connections;

namespace AdoToolkit.Core.TestRuns;

// An open bug of a reported test: associated with one of its test results, linked to its Test Case
// by any work item link, or both. Closed bugs are not reported. A bug that could not be read is
// kept with a null Title, State and WorkItemType. A set's known issues are of this type too, closed
// ones included, of any work item type.
public sealed class AdoTestBug
{
    public required int Id { get; init; }
    public string? Title { get; init; }
    public string? State { get; init; }
    public string? WorkItemType { get; init; }
    public string? TeamProject { get; init; }
    // Proposed, InProgress, Resolved, Completed or Removed as the server names it. Null when the
    // state categories could not be read, so IsOpen comes from the default state names.
    public string? StateCategory { get; init; }
    // True when the state is outside the Completed and Removed categories; null when the bug could
    // not be read. Never false for a test's bug in a retrieved set, since a closed bug is left out;
    // false for a closed known issue.
    public bool? IsOpen { get; init; }
    public bool IsResolved { get; init; }
    // The day the bug was filed, as the server records it, in UTC; null when it could not be read.
    public DateTimeOffset? CreatedDate { get; init; }
    // Who the bug is assigned to; null when nobody is, or when it could not be read.
    public AdoIdentityRef? AssignedTo { get; init; }
    // The tags of the bug, as System.Tags lists them; empty when it has none, or when the server did
    // not return the field (V-45).
    public IReadOnlyList<string> Tags { get; init; } = [];
    // The day the bug was closed, as Microsoft.VSTS.Common.ClosedDate records it, in UTC; null when it
    // is open, when the process does not set it, or when the server did not return it (V-45).
    public DateTimeOffset? ClosedDate { get; init; }
    public bool IsAssociatedWithResult { get; init; }
    public bool IsLinkedToTestCase { get; init; }
    public required Uri WebUrl { get; init; }
}
