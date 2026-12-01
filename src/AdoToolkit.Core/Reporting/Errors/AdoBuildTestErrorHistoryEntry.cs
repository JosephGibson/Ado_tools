namespace AdoToolkit.Core.Reporting.Errors;

// One build of the history of an error: whether the error was there, and how many tests had it.
public sealed class AdoBuildTestErrorHistoryEntry
{
    public required int BuildId { get; init; }
    public required string BuildNumber { get; init; }
    public bool IsCurrent { get; init; }
    public AdoErrorPresence Presence { get; init; }
    // The tests that had the error in that build; 0 unless Presence is Present.
    public int TestCount { get; init; }
    public required Uri WebUrl { get; init; }
}