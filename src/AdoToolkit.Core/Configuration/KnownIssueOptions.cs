namespace AdoToolkit.Core.Configuration;

// One entry of reporting.knownIssues: a work item of one collection that tracks the errors whose
// signatures it lists, or that its patterns match as an error rule's do. The collection is named,
// because reporting is shared by every profile and a work item ID means one work item in one
// collection only; an entry of another collection is ignored.
public sealed class KnownIssueOptions
{
    public const int MaximumEntries = 200;
    public const int MaximumSignatures = 50;
    public const int MaximumPatterns = 20;
    public const int MaximumPatternLength = ErrorRuleOptions.MaximumPatternLength;

    // Normalized as a profile's collection URL.
    public required Uri CollectionUri { get; init; }
    public required int WorkItem { get; init; }
    // Error signatures in lower case, as the report shows them.
    public IReadOnlyList<string> Signatures { get; init; } = [];
    public IReadOnlyList<string> Patterns { get; init; } = [];
}
