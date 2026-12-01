namespace AdoToolkit.Core.TestRuns;

// One pass-1 result listing entry, with its run's ordering key resolved (§15.9 step 3).
internal sealed class TestResultRecord
{
    internal required int RunId { get; init; }
    internal required int ResultId { get; init; }
    internal required int RunOrder { get; init; }
    // The run's PipelineGrouping key; records of one key form one group for classification.
    internal string PipelineKey { get; init; } = "";
    internal string? Outcome { get; init; }
    internal string? AutomatedTestName { get; init; }
    internal string? AutomatedTestStorage { get; init; }
    internal string? TestCaseTitle { get; init; }
    internal string? ResultGroupType { get; init; }
    // The start of a failed result's listed message (ErrorMessageStart); null otherwise.
    internal string? ErrorMessage { get; init; }
    // The first frame of the test's own code in a failed result's listed trace, as an error's key
    // holds it (ErrorText.KeyFrameOf); null without such a frame (V-44).
    internal string? Frame { get; init; }
    internal AdoTestOutcomeClass OutcomeClass => OutcomeClassifier.Classify(Outcome);
    internal bool IsRerunGroup => OutcomeClassifier.IsRerunGroup(ResultGroupType);
}
