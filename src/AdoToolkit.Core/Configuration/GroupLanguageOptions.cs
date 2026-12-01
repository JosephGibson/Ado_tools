namespace AdoToolkit.Core.Configuration;

// reporting.groupLanguages: wildcard patterns that name a build's English and French pipeline groups
// by their stage, job, job instance or run name. A group that a pattern of one language only
// matches is of that language, whatever language the framework texts in it show, so that the
// failed-test report can join the English and French wordings of one error.
public sealed class GroupLanguageOptions
{
    public const int MaximumPatterns = 20;
    public const int MaximumPatternLength = 200;

    public IReadOnlyList<string> English { get; init; } = [];
    public IReadOnlyList<string> French { get; init; } = [];
}
