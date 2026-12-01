using System.Text.Json;
using System.Text.Json.Serialization;
using AdoToolkit.Core.Connections;
using AdoToolkit.Core.TestManagement;

namespace AdoToolkit.Core.TestRuns;

// Test-area wire shapes are assumptions until V-19 to V-23 pass; every field is optional.
internal sealed class TestRunPageDto { public List<TestRunDto>? Value { get; init; } }

internal sealed class TestRunDto
{
    public int Id { get; init; }
    public string? Name { get; init; }
    public string? State { get; init; }
    public bool IsAutomated { get; init; }
    public DateTimeOffset? StartedDate { get; init; }
    public DateTimeOffset? CompletedDate { get; init; }
    public int? TotalTests { get; init; }
    // Run-level aggregates that Server 2020 returns when runStatistics is absent. They are the
    // server's categories, not result outcomes: unanalyzed counts failed results not yet analyzed.
    public int? PassedTests { get; init; }
    public int? NotApplicableTests { get; init; }
    public int? UnanalyzedTests { get; init; }
    public int? IncompleteTests { get; init; }
    public NamedReferenceDto? Build { get; init; }
    // Ignored before parsing: links are rebuilt from the connection and numeric IDs (§18 item 6).
    [JsonIgnore]
    public Uri? Url { get; init; }
    public PipelineReferenceDto? PipelineReference { get; init; }
    public List<RunStatisticDto>? RunStatistics { get; init; }
}

internal sealed class PipelineReferenceDto
{
    public PipelineAttemptReferenceDto? StageReference { get; init; }
    public PipelineAttemptReferenceDto? PhaseReference { get; init; }
    public PipelineAttemptReferenceDto? JobReference { get; init; }
}

// REST 6.0 names each level beside its attempt: stageName, phaseName (a YAML job) and jobName
// (a matrix or parallel leg, or __default). Server 2020 presence is unverified [Verify V-19].
internal sealed class PipelineAttemptReferenceDto
{
    public int? Attempt { get; init; }
    public string? StageName { get; init; }
    public string? PhaseName { get; init; }
    public string? JobName { get; init; }
}

internal sealed class RunStatisticDto
{
    public string? Outcome { get; init; }
    public int Count { get; init; }
}

internal sealed class TestResultListingPageDto { public List<TestResultListingDto>? Value { get; init; } }

// A result as pass 1 and history list it: the fields of §15.9 step 3, and the error message and the
// stack trace, which §15.9 step 3 leaves to the detail read: history compares a test's errors with
// those of earlier builds from them, without a request more, and keeps of the trace only the frame
// of the test's own code. Every other field of a listed result is skipped unread, so a large listing
// costs no more than these fields. Whether Server 2020 lists the message is V-39, the trace V-44.
internal sealed class TestResultListingDto
{
    public int Id { get; init; }
    public string? Outcome { get; init; }
    public string? AutomatedTestName { get; init; }
    public string? AutomatedTestStorage { get; init; }
    public string? TestCaseTitle { get; init; }
    public string? ResultGroupType { get; init; }
    public DateTimeOffset? StartedDate { get; init; }
    public TestCaseReferenceDto? TestCase { get; init; }
    // Read leniently: a value that is not a string must not fail the listing, and so pass 1 or a
    // history build.
    [JsonConverter(typeof(LenientStringConverter))]
    public string? ErrorMessage { get; init; }
    // Only the lines that the record's frame is read from.
    [JsonConverter(typeof(TraceHeadConverter))]
    public string? StackTrace { get; init; }
}

internal sealed class TestResultDto
{
    public int Id { get; init; }
    public string? Outcome { get; init; }
    public string? AutomatedTestName { get; init; }
    public string? AutomatedTestStorage { get; init; }
    public string? TestCaseTitle { get; init; }
    public string? ResultGroupType { get; init; }
    public DateTimeOffset? StartedDate { get; init; }
    public DateTimeOffset? CompletedDate { get; init; }
    public double? DurationInMs { get; init; }
    public string? ErrorMessage { get; init; }
    public string? StackTrace { get; init; }
    public string? ComputerName { get; init; }
    public string? FailureType { get; init; }
    public string? ResolutionState { get; init; }
    public string? Comment { get; init; }
    public int? Priority { get; init; }
    public IdentityDto? Owner { get; init; }
    public IdentityDto? RunBy { get; init; }
    public NamedReferenceDto? TestRun { get; init; }
    // Ignored before parsing; also excluded from extension data.
    [JsonIgnore]
    public Uri? Url { get; init; }
    public FailingSinceDto? FailingSince { get; init; }
    // testCase.id arrives as a string [Verify V-21]; a non-integer is a diagnostic, never a parse failure.
    public TestCaseReferenceDto? TestCase { get; init; }
    public List<AssociatedBugDto>? AssociatedBugs { get; init; }
    public List<CustomFieldDto>? CustomFields { get; init; }
    public List<TestSubResultDto>? SubResults { get; init; }
    public List<TestIterationDto>? IterationDetails { get; init; }
    // Unknown scalar top-level fields become AdditionalFields (§15.11).
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

internal sealed class TestCaseReferenceDto
{
    [JsonConverter(typeof(ReferenceIdConverter))]
    public string? Id { get; init; }
}

// failingSince is { build: BuildReference, date, release }; only the build ID is used.
internal sealed class FailingSinceDto { public BuildReferenceDto? Build { get; init; } }

internal sealed class BuildReferenceDto { public int Id { get; init; } }

internal sealed class AssociatedBugDto { public int Id { get; init; } }

internal sealed class CustomFieldDto
{
    public string? FieldName { get; init; }
    public JsonElement Value { get; init; }
}

internal sealed class TestSubResultDto
{
    public List<CustomFieldDto>? CustomFields { get; init; }
    public int Id { get; init; }
    public int? SequenceId { get; init; }
    public string? DisplayName { get; init; }
    public string? ResultGroupType { get; init; }
    public string? Outcome { get; init; }
    public string? ErrorMessage { get; init; }
    public string? StackTrace { get; init; }
    public string? Comment { get; init; }
    public string? ComputerName { get; init; }
    public DateTimeOffset? StartedDate { get; init; }
    public DateTimeOffset? CompletedDate { get; init; }
    public double? DurationInMs { get; init; }
    public List<TestSubResultDto>? SubResults { get; init; }
}

internal sealed class TestIterationDto
{
    public int Id { get; init; }
    public string? Outcome { get; init; }
    public string? ErrorMessage { get; init; }
    public List<TestIterationParameterDto>? Parameters { get; init; }
    public List<TestActionResultDto>? ActionResults { get; init; }
}

internal sealed class TestIterationParameterDto
{
    public string? ParameterName { get; init; }
    public string? Value { get; init; }
}

internal sealed class TestActionResultDto
{
    public string? ActionPath { get; init; }
    public string? StepIdentifier { get; init; }
    public string? Outcome { get; init; }
    public string? ErrorMessage { get; init; }
}

internal sealed class TestAttachmentPageDto { public List<TestAttachmentDto>? Value { get; init; } }

internal sealed class TestAttachmentDto
{
    public int Id { get; init; }
    public string? FileName { get; init; }
    public string? Comment { get; init; }
    public long? Size { get; init; }
    public string? AttachmentType { get; init; }
}
