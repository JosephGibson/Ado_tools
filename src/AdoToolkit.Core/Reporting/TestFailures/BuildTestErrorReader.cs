using AdoToolkit.Core.Connections;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.TestFailures;

// The errors of a set as Get-AdoBuildTestError returns them: one per error of the tests that the
// report shows, in By error's order, then the errors of earlier builds that the build is known to be
// without. The report's own model reads them, so both say the same.
public static class BuildTestErrorReader
{
    public static IReadOnlyList<AdoBuildTestError> Read(AdoBuildTestFailureSet set, TestFailureReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(options);
        TestFailureReportModel model = TestFailureReportModelBuilder.Build(set, options);
        ErrorClassification errors = model.Errors;
        Uri collection = set.CollectionUri;
        string project = set.Build.TeamProject;
        bool window = model.History.Any(static build => !build.IsCurrent);
        List<AdoBuildTestError> read = [];
        foreach (ErrorClusters.Cluster cluster in ErrorClusters.Of(model))
        {
            if (cluster.Error is not { } error) continue;
            ErrorTrend? trend = error.Id < errors.Trends.Count ? errors.Trends[error.Id] : null;
            IReadOnlyList<ErrorKnownIssue> known = error.Id < errors.KnownIssues.Count ? errors.KnownIssues[error.Id] : [];
            IReadOnlyList<(AdoTestBug Bug, int Tests)> tracked = cluster.Tracked();
            read.Add(new AdoBuildTestError
            {
                BuildId = set.Build.Id, BuildNumber = set.Build.BuildNumber, Signature = error.Signature, Signatures = error.Signatures,
                Kind = error.IsGeneric ? AdoErrorKind.Generic : AdoErrorKind.Specific, Rule = error.Rule is { } rule ? rule.BuiltInId ?? rule.Name : null,
                ExceptionType = cluster.ExceptionType, Message = cluster.Representative.Attempt?.ErrorMessage ?? cluster.Representative.Entry?.Latest.Form.Line,
                TestCount = cluster.Members.Count, PrimaryTestCount = cluster.PrimaryCount,
                Tests = [.. cluster.Members.Select(static member => member.Failure.TestName ?? member.Failure.ShortName)],
                KnownIssueStatus = KnownIssueMatcher.Status(known, tracked),
                KnownIssues = known.Count > 0 ? [.. known.Select(issue => Bug(issue, collection, project))] : [.. tracked.Select(static item => item.Bug)],
                Trend = trend?.Status ?? AdoErrorTrend.Unknown, FirstSeenBuild = trend?.FirstSeen?.BuildId, LastSeenBuild = trend?.LastSeen?.BuildId,
                History = window && trend is not null ? History(trend, model) : [], TeamProject = project, CollectionUri = collection,
            });
        }
        foreach (EarlierError earlier in errors.EarlierErrors)
            read.Add(new AdoBuildTestError
            {
                BuildId = set.Build.Id, BuildNumber = set.Build.BuildNumber, Signature = earlier.Signature, Signatures = [earlier.Signature],
                Kind = earlier.Form.Rule?.IsGeneric == true ? AdoErrorKind.Generic : AdoErrorKind.Specific,
                Rule = earlier.Form.Rule is { } rule ? rule.BuiltInId ?? rule.Name : null, ExceptionType = earlier.Form.PrefixType, Message = earlier.Start,
                TestCount = earlier.Tests.Count, Tests = [.. earlier.Tests.Select(static test => test.Name)],
                KnownIssueStatus = earlier.KnownIssues.Count > 0 ? AdoKnownIssueStatus.Known : AdoKnownIssueStatus.None,
                KnownIssues = [.. earlier.KnownIssues.Select(issue => Bug(issue, collection, project))],
                Trend = earlier.Trend.Status, FirstSeenBuild = earlier.Trend.FirstSeen?.BuildId, LastSeenBuild = earlier.Trend.LastSeen?.BuildId,
                History = History(earlier.Trend, model), TeamProject = project, CollectionUri = collection,
            });
        return read.AsReadOnly();
    }

    // The line of an error's message that names it: after MSTest's "Test method X threw exception:",
    // the exception's line. Public for the console table of AdoBuildTestError.
    public static string? Line(AdoBuildTestError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return ErrorText.KeyLine(error.Message);
    }

    // A work item that the set did not read keeps its ID and its link, in the build's project.
    private static AdoTestBug Bug(ErrorKnownIssue issue, Uri collection, string project) =>
        issue.Bug ?? new AdoTestBug { Id = issue.Id, WebUrl = AdoWebLinks.WorkItem(collection, project, issue.Id) };

    private static IReadOnlyList<AdoBuildTestErrorHistoryEntry> History(ErrorTrend trend, TestFailureReportModel model) =>
        [.. trend.Builds.Select(build => new AdoBuildTestErrorHistoryEntry
        {
            BuildId = build.BuildId, BuildNumber = build.BuildNumber, IsCurrent = build.IsCurrent, Presence = build.Presence, TestCount = build.Tests,
            WebUrl = model.History.FirstOrDefault(summary => summary.BuildId == build.BuildId)?.WebUrl ?? model.BuildUrl,
        })];
}