namespace AdoToolkit.Core.Reporting.Errors;

// Whether an error was in one build of the history.
public enum AdoErrorPresence
{
    // The build was not read, none of the error's tests ran there, or a message of one that failed
    // was not listed whole.
    Unknown,
    // At least one of its tests ran there, and none of them had it.
    Absent,
    Present,
}