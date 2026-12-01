namespace AdoToolkit.Core.Reporting.Errors;

// What the builds of the history say of an error, from the builds where its presence is known.
public enum AdoErrorTrend
{
    // No earlier build is known.
    Unknown,
    // In this build, and absent from every earlier build that is known.
    New,
    // In this build, and in every known build since it first appeared.
    StillFailing,
    // In two runs of known builds with an absence between them, in this build or not.
    Flaky,
    // Known to be absent from this build, after one run of known builds where it was present.
    Fixed,
}