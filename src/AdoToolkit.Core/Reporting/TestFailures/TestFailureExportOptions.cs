using AdoToolkit.Core.Configuration;

namespace AdoToolkit.Core.Reporting.TestFailures;

public sealed class TestFailureExportOptions
{
    public string? Culture { get; init; }
    public string? ConfiguredCulture { get; init; }
    public required CultureInfo SessionCulture { get; init; }
    // Csv writes one file and downloads nothing, so the attachment options have no effect on it.
    public TestFailureReportFormat Format { get; init; } = TestFailureReportFormat.Html;
    // A resolved FileSystem path: a file with the extension of Format, or a directory. Null means Downloads.
    public string? Path { get; init; }
    // Path names a directory that may not exist yet; it is created when the export runs, never in
    // Prepare. Html only: a CSV file goes into an existing directory.
    public bool CreateDirectory { get; init; }
    public bool NoClobber { get; init; }
    public bool SkipAttachments { get; init; }
    public bool AllRunAttachments { get; init; }
    // JSON and text attachments of at most this size are downloaded from every run inside the
    // window, whatever AllRunAttachments says. The same limit decides what a report previews.
    public long MaximumInlineJsonBytes { get; init; } = 262144;
    // Attachments are listed and downloaded only for runs started within this many days before GeneratedAt.
    public int AttachmentWindowDays { get; init; } = TestFailureReportOptions.DefaultAttachmentWindowDays;
    public bool IncludeFlaky { get; init; }
    // reporting.errorRules, tried before the built-in rules.
    public IReadOnlyList<ErrorRuleOptions> ErrorRules { get; init; } = [];
    // reporting.groupLanguages, or null.
    public GroupLanguageOptions? GroupLanguages { get; init; }
    // reporting.knownIssues; an entry of another collection than the set's is ignored.
    public IReadOnlyList<KnownIssueOptions> KnownIssues { get; init; } = [];
    public bool Open { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
    public required string ToolkitVersion { get; init; }
}
