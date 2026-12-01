namespace AdoToolkit.Core.Configuration;

public sealed class ReportingOptions
{
    public string? Culture { get; init; }
    // Tried in this order, before the built-in rules, by the failed-test report.
    public IReadOnlyList<ErrorRuleOptions> ErrorRules { get; init; } = [];
    // The languages declared for pipeline groups, or null when the file declares none.
    public GroupLanguageOptions? GroupLanguages { get; init; }
    // The work items that track errors, in file order.
    public IReadOnlyList<KnownIssueOptions> KnownIssues { get; init; } = [];
}
