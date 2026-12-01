namespace AdoToolkit.Core.Reporting.Errors;

// An error over the builds of the history: its status, and each build with the tests that had it, so
// that an error always there still shows whether it grows.
internal sealed class ErrorTrend
{
    internal required AdoErrorTrend Status { get; init; }
    // One per build of the history, oldest first, the current build last.
    internal required IReadOnlyList<ErrorTrendBuild> Builds { get; init; }
    internal ErrorTrendBuild? FirstSeen => Builds.FirstOrDefault(static build => build.Presence == AdoErrorPresence.Present);
    internal ErrorTrendBuild? LastSeen => Builds.LastOrDefault(static build => build.Presence == AdoErrorPresence.Present);
}