namespace AdoToolkit.Core.Reporting.Errors;

// One build of an error's trend: whether the error was there, and how many tests had it.
internal sealed record ErrorTrendBuild(int BuildId, string BuildNumber, bool IsCurrent, AdoErrorPresence Presence, int Tests);