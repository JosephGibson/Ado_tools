namespace AdoToolkit.Core.TestRuns;

// What one history build says of a test's errors: the distinct starts of the messages of its failed
// results, at most MaximumStarts in record order, each with the pipeline key of its first result,
// which tells in which stage or job it failed, and the distinct frames of the test's own code that
// its results' listed traces gave, at most MaximumFrames; and whether a start or a frame was
// dropped, past its maximum or past the MaximumCharacters that one build keeps. A dropped frame
// matters only to an error that the test's own frame tells apart.
internal sealed class HistoryErrors
{
    internal const int MaximumStarts = 5;
    internal const int MaximumFrames = 5;
    // An invocation caches every history build it reads, so an outage with thousands of distinct
    // messages must stay small: 4 MB of text per build.
    internal const int MaximumCharacters = 2_000_000;

    internal required IReadOnlyList<string> Starts { get; init; }
    // One per start, in the same order.
    internal required IReadOnlyList<string> Keys { get; init; }
    // One list per start, in the same order; empty when no result of that start listed such a frame.
    internal IReadOnlyList<IReadOnlyList<string>> Frames { get; init; } = [];
    internal bool Dropped { get; init; }
    internal bool FramesDropped { get; init; }
}
