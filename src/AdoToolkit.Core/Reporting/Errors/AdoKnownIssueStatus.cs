namespace AdoToolkit.Core.Reporting.Errors;

// Whether a work item names an error.
public enum AdoKnownIssueStatus
{
    // No work item names the error, and no open bug tracks its tests.
    None,
    // Open bugs track tests whose primary error it is; nothing says that they track this error.
    Tracked,
    // An entry of reporting.knownIssues, or a signature in the title or the tags of a work item
    // that the set holds, names the error.
    Known,
}