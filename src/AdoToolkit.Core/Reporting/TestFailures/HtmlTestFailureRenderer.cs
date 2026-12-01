using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AdoToolkit.Core.Connections;
using AdoToolkit.Core.Reporting.Charts;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.Reporting.Highlighting;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.TestFailures;

// One scanned page per build: views for an overview with its table, runs with history, compact
// failure cards, failures grouped by error, and failures grouped by bug. Every section renders
// without scripts; the script switches views, filters, navigates, expands, wraps and copies. Every
// <details> starts closed.
public static class HtmlTestFailureRenderer
{
    private const int MaximumSummaryCharacters = 240;
    private const string BranchPrefix = "refs/heads/";

    public static void Render(TestFailureReportModel model, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(writer);
        new Document(model, writer).Write();
    }

    // First non-empty line of an error, shortened for one-line summaries.
    internal static string? FirstLine(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (string line in SinkEncoding.NormalizeLines(text).Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            return trimmed.Length <= MaximumSummaryCharacters ? trimmed : Shorten(trimmed, MaximumSummaryCharacters) + "…";
        }
        return null;
    }

    // At most length characters, without splitting a surrogate pair: a lone half would reach the
    // sink, where the encoder replaces it with U+FFFD. Document uses it for every other cut.
    private static string Shorten(string text, int length) =>
        text.Length <= length ? text : text[..(length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    // The error line of the last failed attempt, else of any attempt. Public for the console table
    // of AdoTestFailure, which shows the line that the report's tables show.
    public static string? LatestError(AdoTestFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return FirstLine(LatestErrorAttempt(failure)?.ErrorMessage);
    }

    // The attempt that LatestError reads: the last failed attempt with an error line, else the last
    // attempt with one.
    internal static AdoTestAttempt? LatestErrorAttempt(AdoTestFailure failure) =>
        failure.Attempts.LastOrDefault(a => a.OutcomeClass == AdoTestOutcomeClass.Failure && FirstLine(a.ErrorMessage) is not null)
        ?? failure.Attempts.LastOrDefault(a => FirstLine(a.ErrorMessage) is not null);

    // The day a build of the history finished, in the report's offset; null when it is not known.
    // The trend's Since shows it, in the report and in the CSV file.
    internal static DateTimeOffset? FinishedOn(TestFailureReportModel model, int buildId) =>
        model.History.FirstOrDefault(build => build.BuildId == buildId)?.FinishTime is { } time
            ? ReportTime.InOffset(time, model.GeneratedAt.Offset) : null;

    internal static string? Identity(AdoIdentityRef? identity) => identity is null ? null : identity.DisplayName
        + (identity.UniqueName is null ? "" : " <" + identity.UniqueName + ">");

    // The text of one metadata value in the report culture. A custom field keeps the JSON shape
    // the server sent (§15.11), so an array or object shows as compact JSON, never as a type name.
    internal static string? FieldText(object value, CultureInfo culture) => value switch
    {
        string text => text,
        IFormattable formatted => formatted.ToString(null, culture),
        IReadOnlyDictionary<string, object?> or System.Collections.IEnumerable => FieldJson(value),
        _ => value.ToString(),
    };

    private static string FieldJson(object value)
    {
        using MemoryStream buffer = new();
        // The text is encoded again at the HTML sink, so JSON escaping stays minimal and readable.
        using (Utf8JsonWriter json = new(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            WriteJson(json, value);
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    private static void WriteJson(Utf8JsonWriter json, object? value)
    {
        switch (value)
        {
            case null: json.WriteNullValue(); break;
            case string text: json.WriteStringValue(text); break;
            case bool flag: json.WriteBooleanValue(flag); break;
            case long integer: json.WriteNumberValue(integer); break;
            case double number when double.IsFinite(number): json.WriteNumberValue(number); break;
            case AdoIdentityRef identity:
                json.WriteStartObject();
                json.WriteString("displayName", identity.DisplayName);
                if (identity.UniqueName is not null) json.WriteString("uniqueName", identity.UniqueName);
                if (identity.Id is not null) json.WriteString("id", identity.Id);
                json.WriteEndObject();
                break;
            case IReadOnlyDictionary<string, object?> map:
                json.WriteStartObject();
                foreach ((string name, object? item) in map) { json.WritePropertyName(name); WriteJson(json, item); }
                json.WriteEndObject();
                break;
            case System.Collections.IEnumerable items:
                json.WriteStartArray();
                foreach (object? item in items) WriteJson(json, item);
                json.WriteEndArray();
                break;
            default: json.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    // Errors that differ only in URLs, GUIDs, paths, hexadecimal IDs or numbers fall into one group.
    internal static string ErrorKey(string line) => ErrorClusters.Key(line);

    private sealed record BugEntry(AdoTestBug Bug, IReadOnlyList<(AdoTestFailure Failure, AdoTestBug Bug)> Tests);

    // The optional columns of a table of tests; number, test, class, trend, Test Case and the group
    // columns are always there.
    [Flags]
    private enum Columns { None = 0, Bugs = 1, Error = 2, Values = 4, Source = 8, Errors = 16 }

    private sealed class Document(TestFailureReportModel model, TextWriter writer)
    {
        private const int GlanceItems = 3;
        private const int SampleCharacters = 1000, SampleLines = 12;
        // Characters of an error's line when it names the error in a row.
        private const int LabelCharacters = 60;
        // Characters beyond which a metadata value takes a whole row.
        private const int WideField = 48;
        private HashSet<string>? previews;
        private IReadOnlyList<BugEntry>? bugEntries;
        private IReadOnlyList<ErrorClusters.Cluster>? clusters;
        private Dictionary<int, ErrorClusters.Cluster>? clusterOf;
        private Dictionary<ErrorClass, ErrorClusters.Cluster>? clusterOfError;
        private readonly Dictionary<int, TestFailureSignal?> signals = [];
        private CultureInfo Culture => model.Culture;
        private Uri Collection => model.Build.CollectionUri;
        private string Project => model.Build.TeamProject;
        private PipelineGrouping Grouping => model.Grouping;
        private void W(string value) => writer.Write(value);
        private void T(string? value) => W(SinkEncoding.Attribute(value ?? string.Empty));
        private string L(string key) => model.Labels[key];
        private string M(AdoMessage key) => Messages.Get(key, Culture);
        private string F(AdoMessage key, params object[] arguments) => Messages.Get(key, Culture, arguments);
        private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static string Anchor(AdoTestFailure failure) => "f-" + N(failure.Ordinal);
        private static string Anchor(AdoTestFailure failure, AdoTestAttempt attempt) => Anchor(failure) + "-a" + N(attempt.Number);
        // An attempt can hold one attachment twice, from its result's list and from a sub-result's
        // (V-36): the sub-result then tells the two anchors apart. Otherwise the anchor is unchanged.
        private static string Anchor(AdoTestFailure failure, AdoTestAttempt attempt, AdoTestAttachment attachment) =>
            Anchor(failure, attempt)
            + (attachment.SubResultId is int sub && attempt.Attachments.Count(other => other.Id == attachment.Id) > 1 ? "-s" + N(sub) : "")
            + "-att" + N(attachment.Id);
        private string? Duration(TimeSpan? value) => value.HasValue ? F(AdoMessage.TestReportSeconds, value.Value.TotalSeconds) : null;
        // Server times are UTC; every time shows in the export's offset, like the generation time.
        private string? Date(DateTimeOffset? value) =>
            value is { } time ? ReportTime.InOffset(time, model.GeneratedAt.Offset).ToString("g", Culture) : null;
        private static int Attachments(AdoTestFailure failure) => failure.Attempts.Sum(a => a.Attachments.Count);
        private static AdoTestHistoryOutcome Status(AdoTestFailure failure) => failure.Classification == AdoTestFailureClassification.Flaky
            ? AdoTestHistoryOutcome.Flaky : AdoTestHistoryOutcome.Failed;
        private static AdoTestHistoryOutcome Status(AdoTestOutcomeClass outcome) => outcome switch
        {
            AdoTestOutcomeClass.Pass => AdoTestHistoryOutcome.Passed, AdoTestOutcomeClass.Failure => AdoTestHistoryOutcome.Failed, _ => AdoTestHistoryOutcome.Other,
        };
        private string GroupLabel(int? group) => group is int index && index < Grouping.Labels.Count && Grouping.Labels[index] is string label
            ? label : L("NoPipelineName");
        private IReadOnlyList<(int? Group, IReadOnlyList<AdoTestAttempt> Attempts)> Groups(AdoTestFailure failure) => TestFailureGroups.Of(failure, Grouping);
        // __default is the agent's placeholder for an unnamed level, so it shows as no name.
        private static string? PipelineName(string? value) =>
            string.IsNullOrWhiteSpace(value) || string.Equals(value, "__default", StringComparison.OrdinalIgnoreCase) ? null : value;
        private void Heading(int level, string label)
        { W("<h" + N(level) + (level == 2 ? " class=\"section-heading\"" : "") + ">"); T(label); W("</h" + N(level) + ">\n"); }

        internal void Write()
        {
            string script = TestFailureAssets.Read("test-failures.js");
            W("<!doctype html>\n<html lang=\""); T(Culture.Name);
            W("\" data-failure-count=\"" + N(model.Failures.Count) + "\" data-history-count=\"" + N(model.History.Count) + "\">\n<head>\n<meta charset=\"utf-8\">\n");
            W("<meta http-equiv=\"Content-Security-Policy\" content=\""); T(ContentSecurityPolicy.Create([script])); W("\">\n");
            W("<meta name=\"generator\" content=\"AdoToolkit "); T(model.ToolkitVersion); W("\">\n");
            W("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>"); T(L("Heading")); W(" — "); T(model.Build.BuildNumber); W("</title>\n<style>");
            W(TestFailureAssets.Read("report-base.css")); W(TestFailureAssets.Read("test-failures.css")); W("</style>\n</head>\n<body>\n");
            Header();
            W("<main id=\"report-content\">\n");
            // The views in the order of their tabs, so print and a page with scripts blocked read the same.
            Overview();
            Runs();
            Details();
            ByError();
            Bugs();
            Diagnostics();
            W("</main>\n");
            Footer();
            W("<p class=\"copy-feedback\" role=\"status\" data-copy-status hidden data-label-done=\""); T(L("Copied")); W("\" data-label-selected=\""); T(L("SelectCopy")); W("\"></p>\n");
            W("<script>"); W(script); W("</script>\n</body>\n</html>\n");
        }

        private bool HasDiagnostics => model.Diagnostics.Count > 0 || model.Status == AdoTestFailureStatus.Partial;

        private void Header()
        {
            W("<a class=\"skip-link\" href=\"#overview\">"); T(L("Overview")); W("</a>\n<header class=\"top-bar\"><div class=\"top-bar-inner\">\n");
            // The counts lead the band. With scripts on, a count that can filter the tests is a shortcut to its filter.
            W("<div class=\"title-line\">");
            Chip("failed", "✕ " + L("Failed"), model.FailedCount, null);
            Chip("flaky", "≈ " + L("Flaky"), model.FlakyCount, model.FlakyExcluded ? L("NotShown") : null);
            // Attachments that were not listed have no count: 0 would say that the tests have none.
            if (model.AttachmentsListed) Chip("attachments", L("Attachments"), model.Failures.Sum(Attachments), null);
            else Chip("attachments", L("Attachments"), null, L("NotListed"));
            W("<span class=\"report-brand\">"); T(M(AdoMessage.ReportBrand)); W("</span><h1>"); T(L("Heading")); W("</h1>");
            W("<span class=\"pipeline-name\">"); Link(model.DefinitionUrl, model.Build.Definition.Name); W("</span><span class=\"build-number\">");
            Link(model.BuildUrl, model.Build.BuildNumber); W("</span>");
            // To keep the band short, the branch shows by its name and the finish time without its
            // label; the full ref and the label are their titles.
            if (model.Build.SourceBranch is { } branch)
            {
                if (branch.Length > BranchPrefix.Length && branch.StartsWith(BranchPrefix, StringComparison.Ordinal))
                { W("<code title=\""); T(branch); W("\">"); T(branch[BranchPrefix.Length..]); W("</code>"); }
                else { W("<code>"); T(branch); W("</code>"); }
            }
            if (model.Build.SourceVersion is { } version)
            {
                W("<span class=\"commit\" title=\""); T(L("Commit")); W("\">");
                if (model.CommitUrl is not null) Link(model.CommitUrl, version[..7]); else T(version);
                W("</span>");
            }
            if (model.Build.Result is { } result)
            { W("<span class=\"build-result" + (ResultStatus(result) is { } status ? " status-" + status : "") + "\">"); T(result); W("</span>"); }
            if (model.Build.FinishTime is not null) { W("<span title=\""); T(L("Finished")); W("\">"); T(Date(model.Build.FinishTime)); W("</span>"); }
            W("<span class=\"results-link\">"); Link(model.ResultsUrl, L("Result")); W("</span>");
            if (model.Status == AdoTestFailureStatus.Partial)
            { W("<a class=\"partial-link\" href=\"#diagnostics\"><span aria-hidden=\"true\">!</span> "); T(M(AdoMessage.ReportPartial)); W("</a>"); }
            // The views and the filters share the second line of the band.
            W("</div>\n<div class=\"nav-line\"><nav class=\"view-links\" aria-label=\""); T(M(AdoMessage.ReportNavigation)); W("\">");
            foreach ((string id, string label) in Views())
            { W("<a href=\"#" + id + "\" data-view-link=\"" + id + "\">"); T(label); W("</a>"); }
            W("</nav>\n");
            Filters();
            W("</div>\n</div></header>\n");
        }

        // The colour of the build result. The class comes from this list, never from the server's
        // text; a value that is not listed has no colour.
        private static string? ResultStatus(string result) =>
            string.Equals(result, "succeeded", StringComparison.OrdinalIgnoreCase) ? "passed"
            : string.Equals(result, "partiallySucceeded", StringComparison.OrdinalIgnoreCase) ? "flaky"
            : string.Equals(result, "failed", StringComparison.OrdinalIgnoreCase) ? "failed"
            : string.Equals(result, "canceled", StringComparison.OrdinalIgnoreCase) ? "other" : null;

        private IEnumerable<(string Id, string Label)> Views()
        {
            yield return ("overview", L("Overview"));
            yield return ("runs", L("RunsAndHistory"));
            yield return ("details", L("Details"));
            yield return ("by-error", L("ByError"));
            yield return ("bugs", L("OpenBugs") + " " + BugEntries.Count.ToString(Culture));
            if (HasDiagnostics) yield return ("diagnostics", M(AdoMessage.ReportDiagnostics) + " " + model.Diagnostics.Count.ToString(Culture));
        }

        // A chip without a count shows its note only; a count of zero is muted.
        private void Chip(string css, string label, int? count, string? note)
        {
            W("<span class=\"count-chip status-" + css + "\"" + (count == 0 ? " data-zero" : "") + "><span class=\"count-label\">"); T(label); W("</span>");
            if (count is int value) { W("<strong class=\"count-value\">"); T(value.ToString(Culture)); W("</strong>"); }
            if (note is not null) { W("<span class=\"count-note\">"); T(note); W("</span>"); }
            W("</span>");
        }

        private void Filters()
        {
            W("<div class=\"interactive filter-controls\" data-enhance hidden>\n<label class=\"search\">"); T(L("Filter")); W(" <input type=\"search\" data-filter></label>\n");
            if (Grouping.IsGrouped)
            {
                W("<label>"); T(L("FailingIn")); W(" <select data-failing><option value=\"\">"); T(L("AnyGroup")); W("</option>");
                for (int index = 0; index < Grouping.Labels.Count; index++) { W("<option value=\"g" + N(index) + "\">"); T(GroupLabel(index)); W("</option>"); }
                for (int index = 0; index < Grouping.Labels.Count; index++)
                { W("<option value=\"o" + N(index) + "\">"); T(F(AdoMessage.TestReportGroupOnly, GroupLabel(index))); W("</option>"); }
                W("</select></label>\n");
            }
            if (model.Failures.Any(f => f.Classification == AdoTestFailureClassification.Flaky))
            { Toggle("failed", L("Failed"), true); Toggle("flaky", L("Flaky"), true); }
            // Without attachment lists this filter could only hide every test.
            if (model.AttachmentsListed) Toggle("attachments", L("HasAttachments"), false);
            // Only meaningful when some test is tracked; it leaves the tests that still need a bug.
            if (model.Failures.Any(static f => f.HasOpenBug)) Toggle("untracked", L("WithoutOpenBug"), false);
            // They act on the cards only, so the script shows them in Details alone.
            Button("expand", L("ExpandAll"), detailsOnly: true); Button("collapse", L("CollapseAll"), detailsOnly: true);
            W("<span class=\"filter-result-count\" role=\"status\" aria-live=\"polite\" data-filter-count data-label-count=\""); T(L("FilterCount")); W("\"></span>");
            W("</div>\n");
        }

        // The table of tests first, then the build at a glance in one row of cards.
        private void Overview()
        {
            W("<section class=\"view\" id=\"overview\" data-view>\n"); Heading(2, L("Overview"));
            if (model.Failures.Count == 0)
            {
                // A build without a failed test shown may still be without errors of earlier builds.
                W("<p>"); T(L("NoFailures")); W("</p>\n");
                if (HasTriage) { W("<div class=\"glance\">\n"); TriagePanel(); W("</div>\n"); }
                W("</section>\n");
                return;
            }
            W("<p data-no-matches hidden>"); T(L("NoMatches")); W("</p>\n");
            W("<div class=\"table-scroll\"><table class=\"failure-table\">\n"); TableHead(Columns.Bugs | Columns.Error);
            W("<tbody>\n");
            foreach (AdoTestFailure failure in model.Failures) Row(failure, Columns.Bugs | Columns.Error, strip: true);
            W("</tbody></table></div>\n");
            Glance();
            W("</section>\n");
        }

        // The build at a glance: new or recurring, the largest errors, the tests that no open bug
        // tracks, and the groups. Each card is a short list, left out when it would be empty; the
        // cards describe the build, the filters act on the table.
        private void Glance()
        {
            IReadOnlyList<AdoTestFailure> failures = model.Failures;
            int fresh = failures.Count(failure => Signal(failure) is { IsNew: true });
            int recurring = failures.Count(failure => Signal(failure) is { IsNew: false });
            // The specific errors that the most tests had in any failed attempt.
            ErrorClusters.Cluster[] common = [.. Clusters.Where(static cluster => cluster.Error is not null && !cluster.IsGeneric && cluster.Members.Count > 1)
                .OrderByDescending(static cluster => cluster.Members.Count).ThenBy(static cluster => cluster.Number).Take(GlanceItems)];
            // The tests with a generic error, and those whose every error is generic.
            int generic = 0, onlyGeneric = 0;
            for (int index = 0; index < failures.Count; index++)
            {
                IReadOnlyList<ErrorProfileEntry> entries = model.Errors.Profiles[index].Entries;
                if (!entries.Any(static entry => entry.Class.IsGeneric)) continue;
                generic++;
                if (entries.All(static entry => entry.Class.IsGeneric)) onlyGeneric++;
            }
            bool tracked = failures.Any(static failure => failure.HasOpenBug);
            bool triage = HasTriage;
            if (fresh + recurring == 0 && common.Length == 0 && generic == 0 && !tracked && !Grouping.IsGrouped && !triage) return;
            W("<div class=\"glance\">\n");
            if (fresh + recurring > 0)
            {
                int none = failures.Count - fresh - recurring;
                GlancePanel(L("NewAndRecurring"));
                W("<ul class=\"glance-counts\"><li>"); NewChip(L("NewTests")); W(" <strong>" + N(fresh) + "</strong></li><li><span class=\"trend trend-since\">");
                T(L("RecurringTests")); W("</span> <strong>" + N(recurring) + "</strong></li>");
                if (none > 0) { W("<li><span class=\"trend trend-none\">"); T(L("NoComparison")); W("</span> <strong>" + N(none) + "</strong></li>"); }
                W("</ul>");
                // The shares as one bar; the counts above carry the same numbers.
                W("<div class=\"glance-bar\" aria-hidden=\"true\">");
                foreach ((string css, int count) in new[] { ("bar-new", fresh), ("bar-recurring", recurring), ("bar-none", none) })
                    if (count > 0) W("<span class=\"" + css + "\" style=\"--share: " + Share(count, failures.Count) + "\"></span>");
                W("</div></div>\n");
            }
            if (common.Length > 0)
            {
                GlancePanel(L("CommonErrors")); W("<ol class=\"glance-list\">");
                foreach (ErrorClusters.Cluster cluster in common)
                {
                    W("<li><span class=\"glance-count\">" + N(cluster.Members.Count) + "</span> <a class=\"glance-error\" href=\"#e-" + N(cluster.Number) + "\">");
                    if (cluster.Error?.Rule is { } rule) { W("<span class=\"glance-line\">"); T(RuleName(rule)); W("</span></a></li>"); continue; }
                    if (cluster.ExceptionType is { } type) { W("<code class=\"exception-type\">"); T(ErrorClusters.ShortType(type)); W("</code> "); }
                    W("<span class=\"glance-line\">"); T(PlainLine(cluster)); W("</span></a></li>");
                }
                W("</ol></div>\n");
            }
            if (generic > 0)
            {
                GlancePanel(L("GenericErrors"));
                W("<ul class=\"glance-counts\"><li><a href=\"#generic-errors\">"); T(L("WithGenericError")); W("</a> <strong>" + N(generic) + "</strong></li><li><span>");
                T(L("OnlyGenericErrors")); W("</span> <strong>" + N(onlyGeneric) + "</strong></li></ul></div>\n");
            }
            if (tracked)
            {
                // The tests that most need a bug first: the longest failing, then the new ones.
                AdoTestFailure[] untracked = [.. failures.Where(static failure => !failure.HasOpenBug)
                    .OrderByDescending(failure => Signal(failure) is { IsNew: false } signal ? signal.Streak : 0)
                    .ThenByDescending(failure => Signal(failure) is { IsNew: true }).ThenBy(static failure => failure.Ordinal)];
                GlancePanel(L("WithoutOpenBug"));
                W("<p class=\"glance-note\">"); T(F(AdoMessage.TestReportFilterCount, untracked.Length.ToString(Culture), failures.Count.ToString(Culture))); W("</p>");
                if (untracked.Length > 0)
                {
                    W("<ol class=\"glance-list\">");
                    foreach (AdoTestFailure failure in untracked.Take(GlanceItems)) { W("<li>"); GlanceName(failure); W(" "); Trend(failure); W("</li>"); }
                    W("</ol><p class=\"glance-more\"><a href=\"#no-bug\">"); T(L("AllWithoutOpenBug")); W("</a></p>");
                }
                W("</div>\n");
            }
            if (triage) TriagePanel();
            if (Grouping.IsGrouped) GroupPanel();
            W("</div>\n");
        }

        private void GlancePanel(string heading) { W("<div class=\"glance-panel\">"); Heading(3, heading); }

        // The history holds an earlier build, so each error has a trend to say, if only that it is
        // unknown.
        private bool HasWindow => model.History.Any(static build => !build.IsCurrent);

        // Whether the errors say more than their text over the history: a trend that an earlier build
        // tells, an error that this build no longer has, or a work item that names an error or tracks
        // its tests.
        private bool HasTriage => HasWindow && (model.Errors.EarlierErrors.Count > 0 || Clusters.Any(cluster => cluster.Error is { } error
            && (TrendOf(error)?.Status is not (null or AdoErrorTrend.Unknown) || KnownStatus(cluster) != AdoKnownIssueStatus.None)));

        // The errors by trend, those of earlier builds included, and the errors of this build that no
        // work item names.
        private void TriagePanel()
        {
            ErrorClusters.Cluster[] current = [.. Clusters.Where(static cluster => cluster.Error is not null)];
            AdoErrorTrend[] statuses = [.. current.Select(cluster => TrendOf(cluster.Error!)?.Status ?? AdoErrorTrend.Unknown),
                .. model.Errors.EarlierErrors.Select(static error => error.Trend.Status)];
            GlancePanel(L("ErrorTrend")); W("<ul class=\"glance-counts\">");
            foreach (AdoErrorTrend status in new[] { AdoErrorTrend.New, AdoErrorTrend.StillFailing, AdoErrorTrend.Flaky, AdoErrorTrend.Fixed, AdoErrorTrend.Unknown })
            {
                int count = statuses.Count(other => other == status);
                if (count == 0) continue;
                W("<li>");
                if (status == AdoErrorTrend.Fixed) W("<a href=\"#fixed-errors\">");
                TrendChip(status, null);
                if (status == AdoErrorTrend.Fixed) W("</a>");
                W(" <strong>" + N(count) + "</strong></li>");
            }
            // The errors of this build that no work item names nor bug tracks, when it has errors.
            if (current.Length > 0)
            {
                W("<li><span class=\"known-none\">"); T(L("WithoutKnownIssue")); W("</span> <strong>");
                T(current.Count(cluster => KnownStatus(cluster) == AdoKnownIssueStatus.None).ToString(Culture)); W("</strong></li>");
            }
            W("</ul></div>\n");
        }

        private void GlanceName(AdoTestFailure failure)
        { W("<a class=\"glance-name\" href=\"#" + Anchor(failure) + "\" title=\""); T(failure.ShortName); W("\">"); T(failure.ShortName); W("</a>"); }

        // Per group, the tests that ended failed or flaky in it, and those that failed in it alone,
        // as the Failing in filter counts them.
        private void GroupPanel()
        {
            GlancePanel(L("ByGroup"));
            W("<table class=\"glance-table\"><thead><tr><td></td><th scope=\"col\" class=\"num status-failed\"><span aria-hidden=\"true\">✕</span> "); T(L("Failed"));
            W("</th><th scope=\"col\" class=\"num status-flaky\"><span aria-hidden=\"true\">≈</span> "); T(L("Flaky")); W("</th><th scope=\"col\" class=\"num\">"); T(L("OnlyHere"));
            W("</th></tr></thead><tbody>");
            for (int index = 0; index < Grouping.Labels.Count; index++)
            {
                int failed = 0, flaky = 0, only = 0;
                foreach (AdoTestFailure failure in model.Failures)
                {
                    var groups = Groups(failure);
                    AdoTestHistoryOutcome status = TestFailureGroups.Status(groups.FirstOrDefault(group => group.Group == index).Attempts ?? []);
                    if (status == AdoTestHistoryOutcome.Failed) failed++;
                    if (status == AdoTestHistoryOutcome.Flaky) flaky++;
                    if (status == AdoTestHistoryOutcome.Failed && groups.Count(group => group.Group.HasValue && TestFailureGroups.Status(group.Attempts) == AdoTestHistoryOutcome.Failed) == 1) only++;
                }
                W("<tr><th scope=\"row\">"); T(GroupLabel(index)); W("</th>");
                foreach (int count in new[] { failed, flaky, only }) W(count == 0 ? "<td class=\"num text-muted\">0</td>" : "<td class=\"num\">" + N(count) + "</td>");
                W("</tr>");
            }
            W("</tbody></table></div>\n");
        }

        // A share as a CSS percentage, in the invariant culture: a comma would make it invalid.
        private static string Share(int count, int total) => (100d * count / Math.Max(1, total)).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        // The tests grouped by error: each error that a test had in a failed attempt is a group, with
        // the tests whose primary error it is, then the other tests that had it, muted. Specific errors
        // come first, then the generic ones under a heading of their own, then the tests without a
        // message. A group of two tests or more, or of an error with several wordings, also says what
        // its tests have in common and shows a sample of the message.
        private void ByError()
        {
            W("<section class=\"view\" id=\"by-error\" data-view>\n"); Heading(2, L("ByError"));
            if (model.Failures.Count == 0)
            {
                // The errors of earlier builds that this build is known to be without, as the cmdlet lists them.
                W("<p>"); T(L("NoFailures")); W("</p>\n");
                if (model.Errors.EarlierErrors.Count > 0)
                {
                    W("<div class=\"table-scroll\"><table class=\"failure-table by-error\">\n");
                    TableHead(Columns.Bugs | Columns.Errors);
                    EarlierErrors(ColumnCount(Columns.Bugs | Columns.Errors));
                    W("</table></div>\n");
                }
                W("</section>\n");
                return;
            }
            int generic = Clusters.Count(static cluster => cluster.IsGeneric);
            W("<p class=\"cluster-summary\">"); T(F(AdoMessage.TestReportLabelValue, L("DistinctErrors"), Clusters.Count(static cluster => cluster.Error is not null).ToString(Culture)));
            if (generic > 0) { W(" · "); T(F(AdoMessage.TestReportLabelValue, L("Generic"), generic.ToString(Culture))); }
            W(" · "); T(F(AdoMessage.TestReportLabelValue, L("Tests"), model.Failures.Count.ToString(Culture))); W("</p>\n");
            W("<p data-no-matches hidden>"); T(L("NoMatches")); W("</p>\n<div class=\"table-scroll\"><table class=\"failure-table by-error\">\n");
            Columns columns = Columns.Bugs | Columns.Errors
                | (Clusters.Any(static cluster => cluster.Varying.Count > 0 || (!cluster.SingleLayout && cluster.Members.Count > 1)) ? Columns.Values : Columns.None);
            TableHead(columns);
            int span = ColumnCount(columns);
            bool section = false;
            foreach (ErrorClusters.Cluster cluster in Clusters)
            {
                // The section row is a row group of the same table, like a group of the Runs table.
                if (cluster.IsGeneric && !section)
                {
                    section = true;
                    W("<tbody class=\"cluster-section\" id=\"generic-errors\"><tr class=\"group-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span) + "\">");
                    T(L("GenericErrors")); W(" <span class=\"section-note\">"); T(L("GenericNote")); W("</span></th></tr></tbody>\n");
                }
                W("<tbody class=\"error-cluster\" id=\"e-" + N(cluster.Number) + "\"" + (cluster.IsGeneric ? " data-generic" : "")
                    + "><tr class=\"cluster-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span) + "\"><div class=\"cluster-head\">");
                ClusterCount(cluster);
                // A rule names the cluster in place of the exception type, which then stays in the line.
                if (cluster.Error?.Rule is { } rule)
                { W(" <span class=\"cluster-rule\" title=\""); T(F(AdoMessage.TestReportLabelValue, L("Rule"), RuleName(rule))); W("\">"); T(RuleName(rule)); W("</span>"); }
                else if (cluster.ExceptionType is { } type) { W(" <code class=\"exception-type\" title=\""); T(type); W("\">"); T(ErrorClusters.ShortType(type)); W("</code>"); }
                if (cluster.Error is null) { W(" <span class=\"cluster-line no-message\">"); T(L("NoErrorMessage")); W("</span>"); }
                // The stylesheet cuts the line at the width of the table; its title holds all of it.
                else { W(" <code class=\"cluster-line\" title=\""); T(WholeLine(cluster)); W("\">"); ClusterLine(cluster); W("</code>"); }
                // The trend and the known issue end the line, which the stylesheet cuts before them.
                if (cluster.Error is { } named)
                {
                    if (HasWindow) { W(" "); TrendChip(TrendOf(named)?.Status ?? AdoErrorTrend.Unknown, TrendOf(named)); }
                    W(" "); KnownChip(KnownOf(named), cluster.Tracked(), cluster.PrimaryCount);
                }
                W("</div></th></tr>\n");
                if (cluster.Members.Count > 1 || cluster.Error is not null) ClusterFacts(cluster, span);
                foreach (ErrorClusters.Member member in cluster.Members)
                    Row(member.Failure, columns, strip: false, values: (columns & Columns.Values) != 0 ? Values(cluster, member) : null, related: !member.IsPrimary, member: member);
                W("</tbody>\n");
            }
            EarlierErrors(span);
            W("</table></div>\n</section>\n");
        }

        // The errors of earlier builds that this build is known to be without, after the errors of
        // this build. No test of this build has them, so a group holds no row of a test, and neither
        // the filters nor the script that hides an empty error group act on it.
        private void EarlierErrors(int span)
        {
            IReadOnlyList<EarlierError> earlier = model.Errors.EarlierErrors;
            if (earlier.Count == 0) return;
            W("<tbody class=\"fixed-section\" id=\"fixed-errors\"><tr class=\"group-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span) + "\">");
            T(L("FixedErrors")); W(" <span class=\"section-note\">"); T(L("FixedNote")); W("</span></th></tr></tbody>\n");
            for (int index = 0; index < earlier.Count; index++)
            {
                EarlierError error = earlier[index];
                ErrorSignature form = error.Form;
                W("<tbody class=\"fixed-error\" id=\"x-" + N(index + 1) + "\"><tr class=\"cluster-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span) + "\"><div class=\"cluster-head\">");
                W("<span class=\"cluster-count\">"); T(error.Tests.Count.ToString(Culture)); W("</span>");
                int skip = 0;
                if (form.Rule is { } rule)
                { W(" <span class=\"cluster-rule\" title=\""); T(F(AdoMessage.TestReportLabelValue, L("Rule"), RuleName(rule))); W("\">"); T(RuleName(rule)); W("</span>"); }
                else if (form.PrefixType is { } type) { W(" <code class=\"exception-type\" title=\""); T(type); W("\">"); T(ErrorClusters.ShortType(type)); W("</code>"); skip = form.PrefixLength; }
                string line = form.Line[Math.Min(skip, form.Line.Length)..];
                W(" <code class=\"cluster-line\" title=\""); T(line); W("\">"); T(line.Length > MaximumSummaryCharacters ? Shorten(line, MaximumSummaryCharacters) + "…" : line); W("</code> ");
                TrendChip(error.Trend.Status, error.Trend);
                if (error.KnownIssues.Count > 0) { W(" "); KnownChip(error.KnownIssues, [], 0); }
                W("</div></th></tr>\n<tr class=\"cluster-facts\"><td colspan=\"" + N(span) + "\"><div class=\"facts\"><span class=\"fact-group\"><span class=\"fact\">");
                string[] names = [.. error.Tests.Select(static test => AttemptGrouper.ShortName(test.Name, null))];
                T(F(AdoMessage.TestReportLabelValue, L("Tests"), string.Join(", ", names.Take(5)) + (names.Length > 5 ? " +" + (names.Length - 5).ToString(Culture) : "")));
                W("</span>");
                if (error.ListedByText) { W("<span class=\"fact\">"); T(L("ListedByText")); W("</span>"); }
                W("</span>");
                TrendFacts(error.Trend);
                KnownFacts(error.KnownIssues);
                SignatureFact([error.Signature]);
                W("</div></td></tr></tbody>\n");
            }
        }

        // The tests whose primary error this is, then "+n" for the other tests that had it.
        private void ClusterCount(ErrorClusters.Cluster cluster)
        {
            int others = cluster.Members.Count - cluster.PrimaryCount;
            if (others == 0) { W("<span class=\"cluster-count\">"); T(cluster.PrimaryCount.ToString(Culture)); W("</span>"); return; }
            W("<span class=\"cluster-count\" title=\"");
            T(F(AdoMessage.TestReportLabelValue, L("AsPrimary"), cluster.PrimaryCount.ToString(Culture)) + " · " + F(AdoMessage.TestReportLabelValue, L("AsOther"), others.ToString(Culture)));
            W("\">"); T(cluster.PrimaryCount.ToString(Culture)); W(" +"); T(others.ToString(Culture)); W("</span>");
        }

        // What differs in a member's line: the values of its varying slots when the members share a
        // layout, else the whole line. A cluster of one test has nothing that differs.
        private static IReadOnlyList<string> Values(ErrorClusters.Cluster cluster, ErrorClusters.Member member) =>
            cluster.Members.Count < 2 || member.Entry is not { } entry ? []
            : cluster.SingleLayout ? cluster.ValuesOf(member) : [entry.Latest.Form.Line];

        // Where a test's error comes from: how many of its failed attempts had it, which of two equally
        // frequent errors came later, or an attempt that did not fail. The primary row lists the test's
        // other errors; a muted row links its primary error. One line, which the stylesheet cuts at the
        // width of the table; the cell's title holds all of it.
        private void ErrorsCell(ErrorClusters.Member? member)
        {
            if (member?.Entry is not { } entry) { W("<td class=\"col-errors\"></td>"); return; }
            ErrorProfile profile = member.Profile;
            string placement = !entry.Latest.Failed ? L("NotFailedAttempt")
                : entry.Count == profile.FailedAttempts ? L("EveryFailedAttempt")
                : F(member.IsPrimary && profile.IsTie ? AdoMessage.TestReportAttemptsShareLater : AdoMessage.TestReportAttemptsShare, entry.Count, profile.FailedAttempts);
            ErrorProfileEntry[] others = member.IsPrimary ? [.. profile.Others] : [];
            ErrorProfileEntry? primary = member.IsPrimary ? null : profile.Primary;
            // The previous failed build had the same primary error, or another one.
            string? previous = member.IsPrimary && member.Comparison is { } comparison
                ? F(comparison.Same ? AdoMessage.TestReportSameErrorInBuild : AdoMessage.TestReportOtherErrorInBuild, comparison.BuildNumber) : null;
            // The title holds the labels uncut.
            List<string> whole = [placement];
            if (others.Length > 0)
                whole.Add(F(AdoMessage.TestReportLabelValue, L("OtherErrors"),
                    string.Join(", ", others.Select(other => ErrorLabel(other.Class, other.Latest.Form, true) + " ×" + other.Count.ToString(Culture)))));
            else if (primary is not null) whole.Add(F(AdoMessage.TestReportLabelValue, L("PrimaryError"), ErrorLabel(primary.Class, primary.Latest.Form, true)));
            if (previous is not null) whole.Add(previous);
            W("<td class=\"col-errors\" title=\""); T(string.Join(" · ", whole)); W("\"><span class=\"placement\">"); T(placement); W("</span>");
            if (others.Length > 0)
            {
                W(" · <span class=\"other-errors\">");
                Labelled(L("OtherErrors"), () =>
                {
                    for (int index = 0; index < others.Length; index++)
                    {
                        if (index > 0) W(", ");
                        ErrorLink(others[index]); T(" ×" + others[index].Count.ToString(Culture));
                    }
                });
                W("</span>");
            }
            else if (primary is not null) { W(" · <span class=\"other-errors\">"); Labelled(L("PrimaryError"), () => ErrorLink(primary)); W("</span>"); }
            if (previous is not null) { W(" · <span class=\"previous-error\">"); T(previous); W("</span>"); }
            W("</td>");
        }

        private IReadOnlyList<ErrorClusters.Cluster> Clusters => clusters ??= ErrorClusters.Of(model);

        // The cluster of a test's primary error, or of the tests without a message.
        private ErrorClusters.Cluster ClusterOf(AdoTestFailure failure) => (clusterOf ??= Clusters
            .SelectMany(static cluster => cluster.Members.Where(static member => member.IsPrimary).Select(member => (member.Failure.Ordinal, Cluster: cluster)))
            .ToDictionary(static item => item.Ordinal, static item => item.Cluster))[failure.Ordinal];

        private ErrorClusters.Cluster ClusterOf(ErrorClass error) => (clusterOfError ??= Clusters.Where(static cluster => cluster.Error is not null)
            .ToDictionary(static cluster => cluster.Error!, static cluster => cluster))[error];

        // A built-in rule by its name in the report language; a configured rule as the file names it.
        private string RuleName(ErrorRule rule) => rule.BuiltInId is { } id ? L("Rule" + id) : rule.Name;

        // An error in one line: its rule, else its line with the short exception type, cut unless whole.
        private string ErrorLabel(ErrorClass error, ErrorSignature form, bool whole = false)
        {
            if (error.Rule is { } rule) return RuleName(rule);
            string line = form.PrefixType is { } type ? ErrorClusters.ShortType(type) + ": " + form.Line[Math.Min(form.PrefixLength, form.Line.Length)..] : form.Line;
            return whole || line.Length <= LabelCharacters ? line : Shorten(line, LabelCharacters) + "…";
        }

        // A link to an error's cluster, named by its label, with the test's own line as title.
        private void ErrorLink(ErrorProfileEntry entry)
        {
            W("<a href=\"#e-" + N(ClusterOf(entry.Class).Number) + "\" title=\""); T(entry.Latest.Form.Line); W("\">"); T(ErrorLabel(entry.Class, entry.Latest.Form)); W("</a>");
        }

        // A label and a value written by value, as the report culture punctuates "Label: value".
        private void Labelled(string label, Action value)
        {
            string[] parts = F(AdoMessage.TestReportLabelValue, label, "\u0001").Split('\u0001');
            T(parts[0]); value(); T(parts[1]);
        }

        // The first test's key line, without a leading exception type when the cluster shows it, with
        // each value that differs between the tests marked and titled with the values. Cut at the
        // length of the other one-line summaries, never inside a value.
        private void ClusterLine(ErrorClusters.Cluster cluster)
        {
            ErrorClusters.Member first = cluster.Representative;
            int skip = Skip(cluster);
            int left = MaximumSummaryCharacters;
            foreach (ErrorPart part in first.Parts)
            {
                string text = part.Text;
                if (skip >= text.Length) { skip -= text.Length; continue; }
                text = text[skip..];
                skip = 0;
                bool cut = text.Length > left, marked = part.Slot >= 0 && cluster.Varying.Contains(part.Slot);
                // A marked value that does not fit is left out whole.
                if (cut && marked) { W("…"); return; }
                if (cut) text = Shorten(text, left);
                if (marked) { W("<span class=\"error-var\" title=\""); T(Differs(cluster, part.Slot)); W("\">"); T(text); W("</span>"); }
                else T(text);
                if (cut) { W("…"); return; }
                left -= text.Length;
            }
        }

        // The line that ClusterLine shows, uncut.
        private static string WholeLine(ErrorClusters.Cluster cluster)
        {
            string line = string.Concat(cluster.Representative.Parts.Select(static part => part.Text));
            return line[Math.Min(Skip(cluster), line.Length)..];
        }

        // The same line as plain text, for the Overview.
        private static string PlainLine(ErrorClusters.Cluster cluster)
        {
            string line = WholeLine(cluster);
            return line.Length > MaximumSummaryCharacters ? Shorten(line, MaximumSummaryCharacters) + "…" : line;
        }

        // The length of the leading exception type that the heading shows apart; a rule shows instead
        // of the type, which then stays in the line.
        private static int Skip(ErrorClusters.Cluster cluster)
        {
            ErrorClusters.Member first = cluster.Representative;
            return cluster.Error?.Rule is null && first.PrefixType is not null && first.PrefixType == cluster.ExceptionType ? first.PrefixLength : 0;
        }

        // The values of one slot across the cluster's tests: five at most, then how many more.
        private string Differs(ErrorClusters.Cluster cluster, int slot)
        {
            IReadOnlyList<string> values = cluster.Values(slot);
            string shown = string.Join(", ", values.Take(5).Select(static value => value.Length > 80 ? Shorten(value, 79) + "…" : value));
            if (values.Count > 5) shown += " (+" + (values.Count - 5).ToString(CultureInfo.InvariantCulture) + ")";
            return F(AdoMessage.TestReportLabelValue, L("Differs"), shown);
        }

        // What the tests of a cluster share: outcome, trend, bugs, groups and the frame where they
        // fail; then what names its error: its most common values, its builds, its known issues and its
        // signature; then, in the same row, a sample of the first test's message, which takes the full
        // width under the row when it is opened. A group of one test with one wording shows what names
        // its error only, since its row says the rest.
        private void ClusterFacts(ErrorClusters.Cluster cluster, int span)
        {
            AdoTestFailure[] tests = [.. cluster.Members.Select(static member => member.Failure)];
            W("<tr class=\"cluster-facts\"><td colspan=\"" + N(span) + "\"><div class=\"facts\">");
            if (cluster.Members.Count > 1 || cluster.Error is { Forms.Count: > 1 }) SharedFacts(cluster, tests);
            if (cluster.Error is { } error)
            {
                IReadOnlyList<(string Value, int Count)> common = cluster.CommonValues();
                if (common.Count > 0)
                {
                    W("<span class=\"fact-group\"><span class=\"fact\">"); T(L("CommonValues"));
                    foreach ((string value, int count) in common.Take(GlanceItems))
                    {
                        W(" <code title=\""); T(value); W("\">"); T(value.Length > LabelCharacters ? Shorten(value, LabelCharacters) + "…" : value);
                        W("</code> <strong>"); T(F(AdoMessage.TestReportCountOf, count, cluster.Members.Count)); W("</strong>");
                    }
                    W("</span></span>");
                }
                TrendFacts(TrendOf(error));
                KnownFacts(KnownOf(error));
                SignatureFact(error.Signatures);
            }
            // The latest attempt that had this error, which need not be the test's latest error.
            ErrorClusters.Member first = cluster.Representative;
            if ((cluster.Members.Count > 1 || cluster.Error is { Forms.Count: > 1 }) && first.Attempt?.ErrorMessage is { Length: > 0 } message)
            {
                W("<details class=\"cluster-sample\"><summary>"); T(F(AdoMessage.TestReportLabelValue, L("SampleMessage"), first.Failure.ShortName)); W("</summary>");
                Code(Sample(message), CodeLanguage.ErrorMessage); W("</details>");
            }
            W("</div></td></tr>\n");
        }

        // The facts that the tests of a cluster share: outcome, trend, bugs, groups, wordings and the
        // frame where they fail.
        private void SharedFacts(ErrorClusters.Cluster cluster, AdoTestFailure[] tests)
        {
            W("<span class=\"fact-group\">");
            foreach ((AdoTestHistoryOutcome status, string label) in new[] { (AdoTestHistoryOutcome.Failed, L("Failed")), (AdoTestHistoryOutcome.Flaky, L("Flaky")) })
            {
                int count = tests.Count(test => Status(test) == status);
                if (count == 0) continue;
                W("<span class=\"fact status-" + StatusPresentation.Css(status) + "\"><span aria-hidden=\"true\">" + StatusPresentation.Glyph(status) + "</span> ");
                T(label); W(" <strong>" + N(count) + "</strong></span>");
            }
            W("</span>");
            int fresh = tests.Count(test => Signal(test) is { IsNew: true }), recurring = tests.Count(test => Signal(test) is { IsNew: false });
            // Of the tests whose primary error this is and whose previous failed build can be compared,
            // those whose previous error was the same.
            ErrorComparison[] compared = [.. cluster.Members.Where(static member => member.IsPrimary).Select(static member => member.Comparison).OfType<ErrorComparison>()];
            if (fresh + recurring > 0 || compared.Length > 0)
            {
                W("<span class=\"fact-group\">");
                if (fresh > 0) { W("<span class=\"fact\">"); NewChip(L("NewTests")); W(" <strong>" + N(fresh) + "</strong></span>"); }
                if (recurring > 0) { W("<span class=\"fact\"><span class=\"trend trend-since\">"); T(L("RecurringTests")); W("</span> <strong>" + N(recurring) + "</strong></span>"); }
                if (compared.Length > 0)
                {
                    W("<span class=\"fact\">"); T(L("SameAsPrevious")); W(" <strong>");
                    T(F(AdoMessage.TestReportCountOf, compared.Count(static comparison => comparison.Same), compared.Length)); W("</strong></span>");
                }
                W("</span>");
            }
            AdoTestBug[] open = [.. tests.SelectMany(static test => test.Bugs).Where(static bug => bug.Id > 0 && bug.IsOpen == true).DistinctBy(static bug => bug.Id).OrderBy(static bug => bug.Id)];
            int tracked = tests.Count(static test => test.HasOpenBug);
            W("<span class=\"fact-group\">");
            if (tracked > 0)
            {
                W("<span class=\"fact fact-tracked\">"); T(L("WithOpenBug")); W(" <strong>" + N(tracked) + "</strong>");
                foreach (AdoTestBug bug in open.Take(3)) { W(" "); BugChip(bug); }
                if (open.Length > 3) { W(" <span class=\"text-muted\">+" + N(open.Length - 3) + "</span>"); }
                W("</span>");
            }
            if (tracked < tests.Length) { W("<span class=\"fact fact-untracked\">"); T(L("WithoutOpenBug")); W(" <strong>" + N(tests.Length - tracked) + "</strong></span>"); }
            W("</span>");
            GroupFacts(tests);
            // Wordings that pairing joined, with the test and the groups that joined the first two.
            if (cluster.Error is { Forms.Count: > 1 } error)
            {
                W("<span class=\"fact-group\"><span class=\"fact\">"); T(L("Forms")); W(" <strong>" + N(error.Forms.Count) + "</strong></span>");
                if (error.Pairings.Count > 0)
                {
                    ErrorPairing pairing = error.Pairings[0];
                    W("<span class=\"fact\">");
                    T(F(AdoMessage.TestReportPairedBy, model.Errors.Tests[pairing.Test].ShortName, GroupLabel(pairing.EnglishGroup), GroupLabel(pairing.FrenchGroup)));
                    if (error.Pairings.Count > 1) W(" <span class=\"text-muted\">+" + N(error.Pairings.Count - 1) + "</span>");
                    W("</span>");
                }
                W("</span>");
            }
            W("<span class=\"fact-group\">");
            if (cluster.Frame is { } frame)
            {
                W("<span class=\"fact\">"); T(L("CommonFrame")); W(" <code title=\""); T(frame); W("\">"); T(ErrorClusters.ShortFrame(frame));
                W("</code> <strong>" + N(cluster.FrameCount) + "</strong></span>");
            }
            // How far the error spreads: the classes of its tests.
            int classes = tests.Select(static test => AttemptGrouper.ClassName(test.TestName)).Distinct(StringComparer.Ordinal).Count();
            W("<span class=\"fact\">"); T(L("Classes")); W(" <strong>" + N(classes) + "</strong></span></span>");
        }

        private ErrorTrend? TrendOf(ErrorClass error) => error.Id < model.Errors.Trends.Count ? model.Errors.Trends[error.Id] : null;

        private IReadOnlyList<ErrorKnownIssue> KnownOf(ErrorClass error) => error.Id < model.Errors.KnownIssues.Count ? model.Errors.KnownIssues[error.Id] : [];


        private AdoKnownIssueStatus KnownStatus(ErrorClusters.Cluster cluster) =>
            cluster.Error is { } error ? KnownIssueMatcher.Status(KnownOf(error), cluster.Tracked()) : AdoKnownIssueStatus.None;

        // An error's trend, titled with the builds where it was first and last seen when the first is
        // an earlier one.
        private void TrendChip(AdoErrorTrend status, ErrorTrend? trend)
        {
            (string css, string label) = status switch
            {
                AdoErrorTrend.New => ("trend-error-new", L("TrendNewError")),
                AdoErrorTrend.StillFailing => ("trend-still", L("TrendStillFailing")),
                AdoErrorTrend.Flaky => ("trend-flaky", L("TrendFlaky")),
                AdoErrorTrend.Fixed => ("trend-fixed", L("TrendFixed")),
                _ => ("trend-none", L("TrendUnknown")),
            };
            W("<span class=\"trend error-trend " + css + "\"");
            if (trend?.FirstSeen is { IsCurrent: false } first && trend.LastSeen is { } last)
            { W(" title=\""); T(F(AdoMessage.TestReportFirstSeen, first.BuildNumber) + " · " + F(AdoMessage.TestReportLastSeen, last.BuildNumber)); W("\""); }
            W(">"); T(label); W("</span>");
        }

        // Whether a work item names the error: its known issues, else the bug that tracks most of the
        // tests whose primary error it is, with how many of them, else none.
        private void KnownChip(IReadOnlyList<ErrorKnownIssue> known, IReadOnlyList<(AdoTestBug Bug, int Tests)> tracked, int tests)
        {
            if (known.Count > 0)
            {
                W("<span class=\"known-issue\">");
                string[] parts = F(AdoMessage.TestReportKnownIssue, "\u0001").Split('\u0001');
                T(parts[0]); KnownMarker(known[0]); T(parts[1]);
                More(known.Skip(1).Select(static issue => issue.Id));
                W("</span>");
            }
            else if (tracked.Count > 0)
            {
                W("<span class=\"known-tracked\">");
                string[] parts = F(AdoMessage.TestReportTrackedBy, "\u0001", tracked[0].Tests, tests).Split('\u0001');
                T(parts[0]); BugChip(tracked[0].Bug); T(parts[1]);
                More(tracked.Skip(1).Select(static item => item.Bug.Id));
                W("</span>");
            }
            else { W("<span class=\"known-none\">"); T(L("NoKnownIssue")); W("</span>"); }
        }

        // "+n" after a chip, titled with the other work items.
        private void More(IEnumerable<int> ids)
        {
            int[] others = [.. ids];
            if (others.Length == 0) return;
            W(" <span class=\"bug-more\" title=\""); T(string.Join(", ", others.Select(id => "#" + id.ToString(Culture)))); W("\">+" + N(others.Length) + "</span>");
        }

        // A work item that names an error, linked to it in its own project: dashed once closed, grey
        // when the set did not read it.
        private void KnownMarker(ErrorKnownIssue issue)
        {
            AdoTestBug? bug = issue.Bug;
            bool unread = bug?.IsOpen is null;
            W("<a class=\"" + (unread ? "bug-marker bug-unread" : bug!.IsOpen == false ? "known-marker known-closed" : "known-marker") + "\" rel=\"noreferrer\" href=\"");
            T(AdoWebLinks.WorkItem(Collection, bug?.TeamProject ?? Project, issue.Id).AbsoluteUri); W("\" title=\"");
            T(unread ? L("BugNotRead") : bug!.State is { } state ? Joined(bug.Title, state) : bug.Title ?? ""); W("\">#"); T(issue.Id.ToString(Culture)); W("</a>");
        }

        // The earlier builds where the error was seen first and, for an error of earlier builds, last,
        // and how many tests had it in each build of the history: a number, 0 when its tests ran
        // without it, ? when that is not known.
        private void TrendFacts(ErrorTrend? trend)
        {
            if (trend is not { Builds.Count: > 1 }) return;
            W("<span class=\"fact-group\">");
            if (trend.FirstSeen is { IsCurrent: false } first) { W("<span class=\"fact\">"); T(F(AdoMessage.TestReportFirstSeen, first.BuildNumber)); W("</span>"); }
            if (trend.LastSeen is { IsCurrent: false } last) { W("<span class=\"fact\">"); T(F(AdoMessage.TestReportLastSeen, last.BuildNumber)); W("</span>"); }
            W("<span class=\"fact\">"); T(L("TestsPerBuild")); W(" <span class=\"trend-builds\">");
            foreach (ErrorTrendBuild build in trend.Builds)
            {
                (string css, string text) = build.Presence switch
                {
                    AdoErrorPresence.Present => ("present", build.Tests.ToString(Culture)),
                    AdoErrorPresence.Absent => ("absent", "0"),
                    _ => ("unknown", "?"),
                };
                W("<span class=\"trend-build presence-" + css + (build.IsCurrent ? " this-build" : "") + "\" title=\""); T(build.BuildNumber); W("\">"); T(text); W("</span>");
            }
            W("</span></span></span>");
        }

        // Each work item that names the error: its title and state as the set read them, when it was
        // closed, and whether that was before this build was queued.
        private void KnownFacts(IReadOnlyList<ErrorKnownIssue> known)
        {
            if (known.Count == 0) return;
            W("<span class=\"fact-group\">");
            foreach (ErrorKnownIssue issue in known)
            {
                W("<span class=\"fact fact-known\">"); KnownMarker(issue);
                if (issue.Bug is { IsOpen: not null } bug)
                {
                    if (bug.Title is not null) { W(" <span class=\"bug-title\">"); T(bug.Title); W("</span>"); }
                    if (bug.State is not null) { W(" <span class=\"bug-state\">"); T(bug.State); W("</span>"); }
                    if (bug is { IsOpen: false, ClosedDate: { } closed })
                    { W(" <span class=\"bug-closed\">"); T(F(AdoMessage.TestReportClosedOn, ReportTime.InOffset(closed, model.GeneratedAt.Offset).ToString("d", Culture))); W("</span>"); }
                    if (issue.ClosedBeforeBuild) { W(" <strong class=\"closed-before\">"); T(L("ClosedBeforeBuild")); W("</strong>"); }
                }
                else { W(" <span class=\"bug-unread\">"); T(L("BugNotRead")); W("</span>"); }
                W("</span>");
            }
            W("</span>");
        }

        // The signatures of the error as one text to select and paste, titled with where they go.
        private void SignatureFact(IReadOnlyList<string> signatures)
        {
            W("<span class=\"fact-group\"><span class=\"fact fact-signature\" title=\""); T(L("SignatureHint")); W("\">");
            T(signatures.Count > 1 ? L("Signatures") : L("Signature")); W(" <code class=\"signature\">"); T(string.Join(" ", signatures)); W("</code></span></span>");
        }

        // The start of a message: at most SampleLines lines and SampleCharacters characters, then a
        // line with an ellipsis. The test's card holds the whole message.
        private static string Sample(string message)
        {
            string text = SinkEncoding.NormalizeLines(message.Length > 4 * SampleCharacters ? Shorten(message, 4 * SampleCharacters) : message).TrimEnd();
            int end = 0, lines = 1;
            while (end < text.Length && end < SampleCharacters && !(text[end] == '\n' && ++lines > SampleLines)) end++;
            return end >= text.Length ? text : Shorten(text, end).TrimEnd() + "\n…";
        }

        // One entry per bug, each with the tests it is linked to. A bug that was read comes before one
        // that was not; among read bugs the one with the most tests comes first. Ties follow the bug ID.
        private IReadOnlyList<BugEntry> BugEntries => bugEntries ??= [.. model.Failures
            .SelectMany(failure => failure.Bugs.Where(bug => bug.Id > 0).DistinctBy(bug => bug.Id).Select(bug => (Failure: failure, Bug: bug)))
            .GroupBy(item => item.Bug.Id)
            .Select(group => new BugEntry(group.First().Bug, [.. group]))
            .OrderBy(entry => entry.Bug.IsOpen is null ? 1 : 0)
            .ThenByDescending(entry => entry.Bug.IsOpen is null ? 0 : entry.Tests.Count)
            .ThenBy(entry => entry.Bug.Id)];

        // The tests clustered by bug; a test with several bugs has one row under each. Each bug then
        // says what it does not cover: tests of the same Test Case and tests with the same error that
        // are not linked to it. The tests that no open bug tracks come last.
        private void Bugs()
        {
            W("<section class=\"view\" id=\"bugs\" data-view>\n"); Heading(2, L("OpenBugs"));
            if (model.Failures.Count == 0) { W("<p>"); T(L("NoFailures")); W("</p>\n</section>\n"); return; }
            if (BugEntries.Count == 0) { W("<p>"); T(L("NoOpenBugs")); W("</p>\n</section>\n"); return; }
            // How many bugs the report holds, and how many of them were filed after the build was queued.
            // Without a queue time there is no threshold, so the count is left out rather than read as zero.
            W("<p class=\"cluster-summary\">"); T(F(AdoMessage.TestReportLabelValue, L("OpenBugs"), BugEntries.Count.ToString(Culture)));
            if (model.Build.QueueTime is not null)
            {
                W(" · ");
                T(F(AdoMessage.TestReportLabelValue, L("BugsOpenedAfterQueued"), BugEntries.Count(entry => IsNewBug(entry.Bug)).ToString(Culture)));
            }
            W("</p>\n");
            W("<p data-no-matches hidden>"); T(L("NoMatches")); W("</p>\n<div class=\"table-scroll\"><table class=\"failure-table by-error by-bug\">\n");
            TableHead(Columns.Source);
            int span = ColumnCount(Columns.Source);
            foreach (BugEntry entry in BugEntries)
            {
                AdoTestBug bug = entry.Bug;
                AdoTestFailure[] related = RelatedByTestCase(entry);
                (int sameError, ErrorClusters.Cluster? cluster) = SameError(entry, related);
                W("<tbody class=\"error-cluster\" data-bug=\"" + N(bug.Id) + "\"><tr class=\"cluster-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span)
                    + "\"><div class=\"bug-head\"><span class=\"cluster-count\">");
                T(entry.Tests.Count.ToString(Culture)); W("</span> ");
                BugChip(bug);
                W(" <span class=\"bug-summary\">"); BugText(bug);
                if (bug.WorkItemType is { } type && !string.Equals(type, "Bug", StringComparison.OrdinalIgnoreCase)) { W(" <span class=\"bug-state\">"); T(type); W("</span>"); }
                // A bug can live in another project than the build.
                if (bug.TeamProject is { } project && !string.Equals(project, Project, StringComparison.OrdinalIgnoreCase))
                { W(" <span class=\"bug-state\">"); T(F(AdoMessage.TestReportLabelValue, M(AdoMessage.ReportProject), project)); W("</span>"); }
                // What the bug covers, on the same line: its tests, the tests it leaves out, and where its tests fail.
                W(" <span class=\"facts\"><span class=\"fact-group\"><span class=\"fact\">"); T(L("LinkedTests")); W(" <strong>" + N(entry.Tests.Count) + "</strong></span>");
                if (related.Length > 0) { W("<span class=\"fact fact-untracked\">"); T(L("SameTestCase")); W(" <strong>" + N(related.Length) + "</strong></span>"); }
                if (sameError > 0)
                { W("<a class=\"fact fact-untracked\" href=\"#e-" + N(cluster!.Number) + "\">"); T(L("SameError")); W(" <strong>" + N(sameError) + "</strong></a>"); }
                W("</span>"); GroupFacts(entry.Tests.Select(static item => item.Failure)); W("</span></span></div></th></tr>\n");
                foreach ((AdoTestFailure failure, AdoTestBug link) in entry.Tests) Row(failure, Columns.Source, strip: false, source: Source(failure, link));
                foreach (AdoTestFailure failure in related) Row(failure, Columns.Source, strip: false, source: L("SameTestCase"), related: true);
                W("</tbody>\n");
            }
            // The tests that still need a bug, when some test has one: the Overview links here.
            AdoTestFailure[] untracked = [.. model.Failures.Where(static failure => !failure.HasOpenBug)];
            if (untracked.Length > 0 && untracked.Length < model.Failures.Count)
            {
                W("<tbody class=\"error-cluster\" id=\"no-bug\"><tr class=\"cluster-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span)
                    + "\"><div class=\"bug-head\"><span class=\"cluster-count\">" + N(untracked.Length) + "</span> <span class=\"bug-summary\"><span class=\"bug-title\">");
                T(L("WithoutOpenBug")); W("</span></span></div></th></tr>\n");
                foreach (AdoTestFailure failure in untracked) Row(failure, Columns.Source, strip: false, source: string.Empty);
                W("</tbody>\n");
            }
            W("</table></div>\n</section>\n");
        }

        // How one test is linked to a bug: through a test result, through its Test Case, or both. A
        // link through results alone says how many of the test's failed results carry the bug; reruns
        // share their parent result's bugs, so results are counted, not attempts.
        private string Source(AdoTestFailure failure, AdoTestBug bug)
        {
            string? result = null;
            if (bug.IsAssociatedWithResult)
            {
                result = L("Result");
                (int RunId, int ResultId)[] failed = [.. failure.Attempts.Where(static attempt => attempt.OutcomeClass == AdoTestOutcomeClass.Failure)
                    .Select(static attempt => (attempt.RunId, attempt.ResultId)).Distinct()];
                int covered = failure.Attempts.Where(attempt => attempt.OutcomeClass == AdoTestOutcomeClass.Failure && attempt.AssociatedBugIds.Contains(bug.Id))
                    .Select(static attempt => (attempt.RunId, attempt.ResultId)).Distinct().Count();
                if (!bug.IsLinkedToTestCase && covered > 0 && covered < failed.Length)
                    result = F(AdoMessage.TestReportLabelValue, L("Result"), F(AdoMessage.TestReportResultsCovered, covered, failed.Length));
            }
            return string.Join(", ", new[] { result, bug.IsLinkedToTestCase ? L("TestCase") : null }.Where(static label => label is not null));
        }

        // Tests that share a Test Case with a test of the bug and do not have the bug. A bug linked to
        // a Test Case is on every test of it (TestBugResolver), so only a Test Case whose tests reach
        // the bug through test results alone can leave a test out.
        private AdoTestFailure[] RelatedByTestCase(BugEntry entry)
        {
            HashSet<int> cases = [.. entry.Tests.Where(static item => item.Failure.TestCase is { Id: > 0 }).GroupBy(static item => item.Failure.TestCase!.Id)
                .Where(static group => !group.Any(static item => item.Bug.IsLinkedToTestCase)).Select(static group => group.Key)];
            if (cases.Count == 0) return [];
            HashSet<int> linked = [.. entry.Tests.Select(static item => item.Failure.Ordinal)];
            return [.. model.Failures.Where(failure => !linked.Contains(failure.Ordinal) && failure.TestCase is { Id: > 0 } testCase && cases.Contains(testCase.Id))];
        }

        // Tests that had the primary error of a test of the bug in any failed attempt and are neither
        // linked to it nor listed as of the same Test Case, each counted once, with the cluster that
        // holds most of them; a tie goes to the first cluster.
        private (int Count, ErrorClusters.Cluster? Cluster) SameError(BugEntry entry, AdoTestFailure[] related)
        {
            HashSet<int> known = [.. entry.Tests.Select(static item => item.Failure.Ordinal), .. related.Select(static failure => failure.Ordinal)];
            (int Count, ErrorClusters.Cluster? Cluster) best = (0, null);
            HashSet<int> unlinked = [];
            foreach (ErrorClusters.Cluster cluster in entry.Tests.Select(item => ClusterOf(item.Failure)).Where(static cluster => cluster.Error is not null).Distinct()
                .OrderBy(static cluster => cluster.Number))
            {
                int[] tests = [.. cluster.Members.Select(static member => member.Failure.Ordinal).Where(ordinal => !known.Contains(ordinal))];
                unlinked.UnionWith(tests);
                if (tests.Length > best.Count) best = (tests.Length, cluster);
            }
            return (unlinked.Count, best.Cluster);
        }

        // Number, Test Case, test, class, trend, then the optional open bugs, one column per group (or
        // the attempts), and the optional last columns.
        private void TableHead(Columns columns)
        {
            W("<thead><tr><th scope=\"col\">#</th>"); ColumnHead(L("TestCase")); ColumnHead(L("Test")); ColumnHead(L("Class")); ColumnHead(L("Trend"), css: "col-trend");
            if ((columns & Columns.Bugs) != 0) ColumnHead(L("OpenBugs"));
            if (Grouping.IsGrouped)
                for (int index = 0; index < Grouping.Labels.Count; index++) ColumnHead(GroupLabel(index));
            else ColumnHead(L("Attempts"));
            if ((columns & Columns.Error) != 0) ColumnHead(L("LatestError"));
            if ((columns & Columns.Values) != 0) ColumnHead(L("Values"));
            if ((columns & Columns.Errors) != 0) ColumnHead(L("Errors"));
            if ((columns & Columns.Source) != 0) ColumnHead(L("BugSource"));
            W("</tr></thead>\n");
        }

        private int ColumnCount(Columns columns) => 5 + (Grouping.IsGrouped ? Grouping.Labels.Count : 1)
            + ((columns & Columns.Bugs) != 0 ? 1 : 0) + ((columns & Columns.Error) != 0 ? 1 : 0) + ((columns & Columns.Values) != 0 ? 1 : 0)
            + ((columns & Columns.Errors) != 0 ? 1 : 0) + ((columns & Columns.Source) != 0 ? 1 : 0);

        // One test: each part in a column of its own, so parts line up from row to row. values are
        // the parts of its error that differ in its cluster; source, when given, is how it is linked;
        // member is the test in a cluster of By error, which the Errors column reads.
        private void Row(AdoTestFailure failure, Columns columns, bool strip, string? source = null, IReadOnlyList<string>? values = null, bool related = false,
            ErrorClusters.Member? member = null)
        {
            string anchor = Anchor(failure);
            W("<tr data-index-for=\"" + anchor + "\"" + (related ? " class=\"related\"" : "") + ">"); Number(failure);
            W("<td class=\"col-case\">");
            if (failure.TestCase is { Id: > 0 } testCase) Link(AdoWebLinks.WorkItem(Collection, Project, testCase.Id), "#" + testCase.Id.ToString(Culture));
            else W("<span class=\"text-muted\">—</span>");
            W("</td><td class=\"col-test\"><a href=\"#" + anchor + "\">"); TestName(failure); W("</a></td><td class=\"col-class\">");
            // The class name only; the card shows the full name.
            if (AttemptGrouper.ClassName(failure.TestName) is { } type) { W("<span class=\"class-name\" title=\""); T(type); W("\">"); T(type); W("</span>"); }
            W("</td><td class=\"col-trend\">"); Trend(failure); W("</td>");
            if ((columns & Columns.Bugs) != 0) BugCell(failure);
            IReadOnlyList<(int? Group, IReadOnlyList<AdoTestAttempt> Attempts)> groups = Groups(failure);
            if (Grouping.IsGrouped)
                for (int index = 0; index < Grouping.Labels.Count; index++)
                    GroupCell(failure, groups.FirstOrDefault(g => g.Group == index).Attempts ?? [], strip);
            else GroupCell(failure, failure.Attempts, strip);
            if ((columns & Columns.Error) != 0)
            {
                // The cell cuts a long line; the title holds all of it.
                string? line = LatestError(failure);
                W("<td class=\"col-error\"");
                if (line is not null) { W(" title=\""); T(line); W("\""); }
                W(">"); T(line); W("</td>");
            }
            if ((columns & Columns.Values) != 0)
            {
                W("<td class=\"col-values\">");
                if (values is { Count: > 0 }) { string text = string.Join(" · ", values); W("<span class=\"values\" title=\""); T(text); W("\">"); T(text); W("</span>"); }
                W("</td>");
            }
            if ((columns & Columns.Errors) != 0) ErrorsCell(member);
            if (source is not null) { W("<td class=\"col-source\">"); T(source); W("</td>"); }
            W("</tr>\n");
        }

        // The short name, cut by the stylesheet when it is long; its title holds all of it.
        private void TestName(AdoTestFailure failure)
        { W("<span class=\"test-name\" title=\""); T(failure.ShortName); W("\">"); T(failure.ShortName); W("</span>"); }

        private TestFailureSignal? Signal(AdoTestFailure failure)
        {
            if (!signals.TryGetValue(failure.Ordinal, out TestFailureSignal? signal)) signals[failure.Ordinal] = signal = TestFailureSignal.Of(failure.History);
            return signal;
        }

        // New, or since when the test fails, linked to that build's test results; nothing when there is
        // no comparison. The title says how many builds in a row.
        private void Trend(AdoTestFailure failure)
        {
            if (Signal(failure) is not { } signal) return;
            if (signal.IsNew) { NewChip(L("New")); return; }
            AdoTestHistoryEntry first = failure.History[^signal.Streak];
            W("<a class=\"trend trend-since\" rel=\"noreferrer\" href=\""); T(AdoWebLinks.BuildTestResult(Collection, Project, first.BuildId).AbsoluteUri); W("\" title=\"");
            T(F(AdoMessage.TestReportInARowSince, signal.Streak, first.BuildNumber)); W("\">");
            T(BuildDate(first.BuildId) is { } date ? F(AdoMessage.TestReportSince, date) : F(AdoMessage.TestReportSinceBuild, first.BuildNumber)); W("</a>");
        }

        private string? BuildDate(int buildId) => FinishedOn(model, buildId)?.ToString("d", Culture);

        private void NewChip(string label) { W("<span class=\"trend trend-new\"><span aria-hidden=\"true\">✦</span> "); T(label); W("</span>"); }

        // A bug filed at or after the build went into the queue. Only a bug read whole makes the claim:
        // IsOpen is null both for a bug that never came back and for one that came back without a state,
        // and the second has a creation date. Both sides are instants, so no offset enters the comparison.
        // The queue time is the only threshold the data supports, and it has no upper bound.
        private bool IsNewBug(AdoTestBug bug) => bug.IsOpen == true
            && model.Build.QueueTime is { } queued && bug.CreatedDate is { } created && created >= queued;

        // A bug as a chip, the same wherever it shows, linked to the bug in its own project: red when it
        // is open, a lighter red with the new glyph when it was opened after the build was queued, grey
        // when it could not be read.
        private void BugChip(AdoTestBug bug)
        {
            bool unread = bug.IsOpen is null, opened = IsNewBug(bug);
            W("<a class=\"" + (unread ? "bug-marker bug-unread" : opened ? "open-bug-marker bug-new" : "open-bug-marker") + "\" rel=\"noreferrer\" href=\"");
            T(AdoWebLinks.WorkItem(Collection, bug.TeamProject ?? Project, bug.Id).AbsoluteUri); W("\"");
            if ((unread ? L("BugNotRead") : opened ? Joined(bug.Title, L("BugOpenedAfterQueued")) : bug.Title) is { } title)
            { W(" title=\""); T(title); W("\""); }
            W(">");
            if (!unread) { W("<span class=\"sr-only\">"); T(opened ? Joined(L("OpenBug"), L("BugOpenedAfterQueued")) : L("OpenBug")); W(" </span>"); }
            if (opened) W("<span aria-hidden=\"true\">✦</span> ");
            T("#" + bug.Id.ToString(Culture)); W("</a>");
        }

        // The bug's title and state after its chip, then what the report knows about a bug it read whole:
        // when it was filed, whether that was after the build was queued, and who has it. A bug that
        // could not be read says only that, so no line pairs a date with Not read.
        private void BugText(AdoTestBug bug)
        {
            if (bug.Title is not null) { W(" <span class=\"bug-title\">"); T(bug.Title); W("</span>"); }
            if (bug.State is not null) { W(" <span class=\"bug-state\">"); T(bug.State); W("</span>"); }
            if (bug.IsOpen is null) { W(" <span class=\"bug-unread\">"); T(L("BugNotRead")); W("</span>"); return; }
            W(" <span class=\"bug-meta\">");
            if (bug.CreatedDate is { } created)
            {
                W("<span class=\"bug-created\">");
                T(F(AdoMessage.TestReportLabelValue, M(AdoMessage.ReportCreatedDate), ReportTime.InOffset(created, model.GeneratedAt.Offset).ToString("d", Culture)));
                W("</span>");
            }
            // The word, in the chip's own lighter red: the filled violet chip stays the test's New alone.
            if (IsNewBug(bug))
            { W("<span class=\"trend bug-new\" title=\""); T(L("BugOpenedAfterQueued")); W("\"><span aria-hidden=\"true\">✦</span> "); T(L("New")); W("</span>"); }
            W("<span class=\"bug-assignee\">");
            T(bug.AssignedTo is { } owner ? F(AdoMessage.TestReportLabelValue, M(AdoMessage.ReportAssignedTo), owner.DisplayName) : L("Unassigned"));
            W("</span></span>");
        }

        // Two labels on one line of text, for a chip's title and for what a screen reader reads out.
        private static string Joined(string? first, string second) => first is null ? second : first + ", " + second;

        // Per pipeline group, how many of the tests ended failed or flaky in it.
        private void GroupFacts(IEnumerable<AdoTestFailure> tests)
        {
            if (!Grouping.IsGrouped) return;
            AdoTestFailure[] list = [.. tests];
            W("<span class=\"fact-group\">");
            for (int index = 0; index < Grouping.Labels.Count; index++)
            {
                int count = list.Count(test => TestFailureGroups.Status(Groups(test).FirstOrDefault(group => group.Group == index).Attempts ?? [])
                    is AdoTestHistoryOutcome.Failed or AdoTestHistoryOutcome.Flaky);
                if (count > 0) { W("<span class=\"fact\">"); T(GroupLabel(index)); W(" <strong>" + N(count) + "</strong></span>"); }
            }
            W("</span>");
        }

        // The lowest-numbered open bug, with how many more; else a bug that could not be read; else
        // nothing.
        private void BugCell(AdoTestFailure failure)
        {
            W("<td class=\"col-bug\">");
            AdoTestBug[] open = [.. failure.Bugs.Where(static bug => bug.Id > 0 && bug.IsOpen == true).OrderBy(static bug => bug.Id)];
            if (open.Length > 0)
            {
                BugChip(open[0]);
                if (open.Length > 1)
                { W(" <span class=\"bug-more\" title=\""); T(string.Join(", ", open.Skip(1).Select(other => "#" + other.Id.ToString(Culture)))); W("\">+" + N(open.Length - 1) + "</span>"); }
            }
            else if (failure.Bugs.FirstOrDefault(static bug => bug.Id > 0 && bug.IsOpen is null) is { } unread) BugChip(unread);
            W("</td>");
        }

        // The status glyph and the ordinal, in a span of its own so that 1, 10 and 100 end at the same place;
        // the stylesheet sizes the span to the largest ordinal.
        private void Number(AdoTestFailure failure)
        { W("<td class=\"col-number\">"); Glyph(Status(failure)); W(" <span class=\"ordinal\">" + N(failure.Ordinal) + "</span></td>"); }

        private void GroupCell(AdoTestFailure failure, IReadOnlyList<AdoTestAttempt> attempts, bool strip)
        {
            W("<td class=\"col-group\">");
            if (attempts.Count == 0) { W("<span class=\"text-muted\">—</span></td>"); return; }
            GroupStatus(attempts);
            if (strip) Strip(failure, attempts, links: true);
            W("</td>");
        }

        // Glyph, hidden status word and failed/total count, for a table cell.
        private void GroupStatus(IReadOnlyList<AdoTestAttempt> attempts)
        {
            AdoTestHistoryOutcome status = TestFailureGroups.Status(attempts);
            W("<span class=\"group-status status-" + StatusPresentation.Css(status) + "\" title=\"");
            T(F(AdoMessage.TestReportGroupFailed, attempts.Count(a => a.OutcomeClass == AdoTestOutcomeClass.Failure), attempts.Count)); W("\"><span aria-hidden=\"true\">" + StatusPresentation.Glyph(status) + "</span> ");
            W("<span class=\"sr-only\">"); T(StatusPresentation.Label(status, Culture)); W("</span>");
            T(attempts.Count(a => a.OutcomeClass == AdoTestOutcomeClass.Failure).ToString(Culture) + "/" + attempts.Count.ToString(Culture)); W("</span>");
        }

        // One square per attempt: filled for a failure, hollow for a pass, dashed otherwise.
        private void Strip(AdoTestFailure failure, IReadOnlyList<AdoTestAttempt> attempts, bool links)
        {
            W(links ? " <span class=\"mini-strip\">" : " <span class=\"mini-strip\" aria-hidden=\"true\">");
            foreach (AdoTestAttempt attempt in attempts)
            {
                AdoTestHistoryOutcome status = Status(attempt.OutcomeClass);
                if (!links) { W("<span class=\"sq status-" + StatusPresentation.Css(status) + "\"></span>"); continue; }
                W("<a class=\"sq status-" + StatusPresentation.Css(status) + "\" href=\"#" + Anchor(failure, attempt) + "\" aria-label=\"");
                T(F(AdoMessage.TestReportLabelValue, F(AdoMessage.TestReportAttemptOf, attempt.Number, failure.Attempts.Count), StatusPresentation.Label(status, Culture)));
                W("\"></a>");
            }
            W("</span>");
        }

        private void Glyph(AdoTestHistoryOutcome status)
        {
            W("<span class=\"status-glyph status-" + StatusPresentation.Css(status) + "\" role=\"img\" aria-label=\""); T(StatusPresentation.Label(status, Culture));
            W("\">" + StatusPresentation.Glyph(status) + "</span>");
        }

        private void Details()
        {
            W("<section class=\"view\" id=\"details\" data-view>\n"); Heading(2, L("Details"));
            if (model.Failures.Count == 0) { W("<p>"); T(L("NoFailures")); W("</p>\n"); }
            else { W("<p data-no-matches hidden>"); T(L("NoMatches")); W("</p>\n"); }
            foreach (AdoTestFailure failure in model.Failures) Card(failure);
            W("</section>\n");
        }

        private void Card(AdoTestFailure failure)
        {
            string anchor = Anchor(failure);
            IReadOnlyList<(int? Group, IReadOnlyList<AdoTestAttempt> Attempts)> groups = Groups(failure);
            AdoTestAttempt? latest = LatestErrorAttempt(failure);
            W("<article class=\"card failure-card\" id=\"" + anchor + "\" tabindex=\"-1\" data-attempt-count=\"" + N(failure.Attempts.Count)
                + "\" data-classification=\"" + StatusPresentation.Css(Status(failure)) + "\" data-attachment-count=\"" + N(Attachments(failure)) + "\"");
            if (failure.TestCase is { Id: > 0 } testCase) W(" data-test-case=\"" + N(testCase.Id) + "\"");
            if (failure.HasOpenBug) W(" data-open-bug");
            if (Grouping.IsGrouped)
                W(" data-failing=\"" + string.Join(' ', groups.Where(g => g.Group.HasValue && TestFailureGroups.Status(g.Attempts) == AdoTestHistoryOutcome.Failed)
                    .Select(g => N(g.Group!.Value))) + "\"");
            // The attempt behind the latest error, which the script opens when the test is reached.
            if (latest is not null) W(" data-latest-error=\"" + Anchor(failure, latest) + "\"");
            W(">\n<header><span class=\"failure-number\" aria-hidden=\"true\">" + N(failure.Ordinal) + "</span>"); StatusPresentation.Write(writer, Status(failure), Culture);
            // The class leads the name, so a card says where the test lives without its full name.
            W("<h3 data-short-name>");
            if (AttemptGrouper.ClassName(failure.TestName) is { } type) { W("<span class=\"card-class\">"); T(type + "."); W("</span>"); }
            T(failure.ShortName); W("</h3>"); TestCaseHeading(failure.TestCase);
            W("<span class=\"card-links\">");
            if (failure.Attempts.Count > 0)
            { AdoTestAttempt last = failure.Attempts[^1]; Link(Result(last.RunId, last.ResultId), L("Result")); Link(AdoWebLinks.TestRun(Collection, Project, last.RunId), L("Run")); }
            W("</span></header>\n");
            if (failure.TestName is not null)
            { W("<div class=\"name-section\"><code data-full-name data-copy-value>"); T(failure.TestName); W("</code> "); Button("copy", L("Copy"), description: L("FullName")); W("</div>\n"); }
            // What triage asks first, new or recurring, tracked or not, and what the attempts left
            // behind, comes before the metadata; the rows share one label column.
            bool history = failure.History.Count > 0, bugs = failure.Bugs.Any(static bug => bug.Id > 0), files = Attachments(failure) > 0;
            if (history || bugs || files)
            {
                W("<div class=\"card-facts\">");
                if (history)
                {
                    W("<div class=\"card-history\"><span class=\"strip-label\">"); T(L("History")); W("</span><div class=\"history-line\">");
                    HistoryStrip.Write(writer, failure.History, Collection, Project, Culture, entry => BuildDate(entry.BuildId));
                    Trend(failure);
                    W("</div></div>");
                }
                BugList(failure.Bugs);
                CardAttachments(failure);
                W("</div>\n");
            }
            W("<dl class=\"metadata-grid\">"); Field(L("Storage"), failure.Storage); Field(M(AdoMessage.ReportTitle), failure.Title);
            Field(L("Owner"), Identity(failure.Owner)); Field(M(AdoMessage.ReportPriority), failure.Priority); W("</dl>\n");
            foreach ((int? group, IReadOnlyList<AdoTestAttempt> attempts) in groups)
            {
                if (!Grouping.IsGrouped)
                {
                    PipelineNames(attempts);
                    foreach (AdoTestAttempt attempt in attempts) Attempt(failure, attempt);
                    continue;
                }
                W("<details class=\"attempt-group\" id=\"" + anchor + "-g" + N((group ?? Grouping.Labels.Count) + 1) + "\"><summary><span class=\"group-label\">");
                T(GroupLabel(group)); W("</span> "); StatusPresentation.Write(writer, TestFailureGroups.Status(attempts), Culture);
                W(" <span class=\"group-count\">"); T(F(AdoMessage.TestReportGroupFailed, attempts.Count(a => a.OutcomeClass == AdoTestOutcomeClass.Failure), attempts.Count)); W("</span>");
                Strip(failure, attempts, links: false); W("</summary>\n");
                PipelineNames(attempts);
                foreach (AdoTestAttempt attempt in attempts) Attempt(failure, attempt);
                W("</details>\n");
            }
            W("</article>\n");
        }

        // The test's attachments without opening an attempt: each file name once, from the last attempt
        // that has it, linked to its original, then the attempt it comes from, whose list holds the
        // local copy and the preview, and how many attempts have a file of that name.
        private void CardAttachments(AdoTestFailure failure)
        {
            var files = Groups(failure).SelectMany(static group => group.Attempts)
                .SelectMany(static attempt => attempt.Attachments.Select(attachment => (Attempt: attempt, Attachment: attachment)))
                .GroupBy(static item => item.Attachment.FileName, StringComparer.Ordinal).ToArray();
            if (files.Length == 0) return;
            W("<div class=\"card-attachments\"><span class=\"strip-label\">"); T(L("Attachments")); W("</span><ul class=\"attachment-summary\">");
            foreach (var file in files)
            {
                (AdoTestAttempt attempt, AdoTestAttachment attachment) = file.Last();
                int attempts = file.Select(static item => item.Attempt.Number).Distinct().Count();
                W("<li>");
                Link(AdoWebLinks.TestResultAttachment(Collection, Project, attachment.RunId, attachment.ResultId, attachment.Id, attachment.SubResultId), attachment.FileName);
                if (attachment.Size.HasValue) { W(" "); Size(attachment.Size.Value, " class=\"attachment-size\""); }
                W(" <a class=\"attachment-attempt\" href=\"#" + Anchor(failure, attempt, attachment) + "\">"); T(F(AdoMessage.TestReportAttemptOf, attempt.Number, failure.Attempts.Count)); W("</a>");
                if (attempts > 1)
                {
                    W(" <span class=\"attachment-more\" title=\""); T(F(AdoMessage.TestReportLabelValue, L("Attempts"), string.Join(", ", file.Select(static item => item.Attempt.Number).Distinct().Select(number => number.ToString(Culture)))));
                    W("\">×" + N(attempts) + "</span>");
                }
                W("</li>");
            }
            W("</ul></div>");
        }

        private void Attempt(AdoTestFailure failure, AdoTestAttempt attempt)
        {
            W("<details class=\"attempt\" id=\"" + Anchor(failure, attempt) + "\">");
            // Title, status, duration and machine keep their places from one attempt to the next, even
            // when a value is missing; the server's own outcome, when it adds to the status, follows them.
            W("<summary><span class=\"attempt-title\">"); T(F(AdoMessage.TestReportAttemptOf, attempt.Number, failure.Attempts.Count)); W("</span> ");
            StatusPresentation.Write(writer, Status(attempt.OutcomeClass), Culture);
            W(" <span class=\"attempt-meta attempt-duration\">"); T(Duration(attempt.Duration)); W("</span>");
            W(" <span class=\"attempt-meta attempt-machine\""); if (attempt.ComputerName is not null) { W(" title=\""); T(attempt.ComputerName); W("\""); }
            W(">"); T(attempt.ComputerName); W("</span>");
            if (OutcomeText(attempt.Outcome, attempt.OutcomeClass) is { } outcome) { W(" <span class=\"attempt-outcome\">"); T(outcome); W("</span>"); }
            if (SummaryLine(attempt.ErrorMessage) is { } line) { W(" <span class=\"attempt-error\">"); T(line); W("</span>"); }
            W("</summary>\n<dl class=\"metadata-grid\">");
            AdoTestRun? run = model.Runs.FirstOrDefault(r => r.Id == attempt.RunId);
            Field(L("Source"), L(attempt.Source.ToString()));
            FieldLink(L("Run"), AdoWebLinks.TestRun(Collection, Project, attempt.RunId),
                string.IsNullOrEmpty(run?.Name) ? attempt.RunId.ToString(Culture) : run.Name + " (" + attempt.RunId.ToString(Culture) + ")");
            FieldLink(L("Result"), Result(attempt.RunId, attempt.ResultId), attempt.ResultId.ToString(Culture));
            Field(L("Started"), Date(attempt.StartedDate)); Field(L("Finished"), Date(attempt.CompletedDate));
            Field(M(AdoMessage.ReportId), attempt.SubResultId); Field(L("RunBy"), Identity(attempt.RunBy));
            Field(L("FailureType"), attempt.FailureType); Field(L("Resolution"), attempt.ResolutionState);
            // A build of the history window shows its number; an older one, its ID.
            if (attempt.FailingSinceBuildId is int since and > 0)
                FieldLink(L("FailingSince"), AdoWebLinks.Build(Collection, Project, since),
                    model.History.FirstOrDefault(build => build.BuildId == since)?.BuildNumber ?? since.ToString(Culture));
            // An associated ID that is not among the test's bugs is a closed bug, which the report leaves out.
            // A bug can live in another project than the build.
            foreach (int bug in attempt.AssociatedBugIds.Where(id => id > 0).Distinct())
                if (failure.Bugs.FirstOrDefault(known => known.Id == bug) is { } known)
                { W("<div><dt>"); T(L("Bugs")); W("</dt><dd>"); BugChip(known); W("</dd></div>"); }
            Field(L("Comment"), attempt.Comment); W("</dl>\n");
            // Every attempt shows its own message and trace, even when an earlier attempt had the same text.
            Code(attempt.ErrorMessage, CodeLanguage.ErrorMessage); Code(attempt.StackTrace, CodeLanguage.StackTrace);
            if (attempt.SubResults.Count > 0)
            {
                Heading(4, L("SubResults"));
                foreach (AdoTestSubResult sub in attempt.SubResults) SubResult(sub);
            }
            if (attempt.Iterations.Count > 0)
            {
                Heading(4, L("Iterations"));
                foreach (AdoTestIteration iteration in attempt.Iterations) Iteration(iteration);
            }
            AttachmentList(failure, attempt);
            Fields(L("CustomFields"), attempt.CustomFields); Fields(L("AdditionalFields"), attempt.AdditionalFields);
            W("</details>\n");
        }

        // The line an attempt's summary shows: its error's key line, so that after MSTest's "Test method X
        // threw exception:" the exception itself shows, cut like the other one-line summaries.
        private static string? SummaryLine(string? message) => ErrorClusters.KeyLine(message) is { } line
            ? line.Length <= MaximumSummaryCharacters ? line : Shorten(line, MaximumSummaryCharacters) + "…" : null;

        // Runs of one group share their pipeline names, so they show once per group, not per attempt.
        private void PipelineNames(IReadOnlyList<AdoTestAttempt> attempts)
        {
            AdoTestRun? run = attempts.Select(a => model.Runs.FirstOrDefault(r => r.Id == a.RunId)).FirstOrDefault(r => r is not null);
            if (run is null || (PipelineName(run.StageName) ?? PipelineName(run.PhaseName) ?? PipelineName(run.JobName)) is null) return;
            W("<dl class=\"metadata-grid pipeline-names\">"); Field(L("Stage"), PipelineName(run.StageName)); Field(L("Job"), PipelineName(run.PhaseName));
            Field(L("Instance"), PipelineName(run.JobName)); W("</dl>\n");
        }

        private void SubResult(AdoTestSubResult sub, int headingLevel = 5)
        {
            W("<section class=\"sub-result\" data-sub-result=\"" + N(sub.Id) + "\">"); Heading(headingLevel, sub.DisplayName ?? sub.Id.ToString(Culture));
            Outcome(sub.Outcome, sub.OutcomeClass);
            W("<dl class=\"metadata-grid\">"); Field(M(AdoMessage.ReportId), sub.Id); Field(L("Sequence"), sub.SequenceId); Field(L("GroupType"), sub.ResultGroupType);
            Field(L("Started"), Date(sub.StartedDate)); Field(L("Finished"), Date(sub.CompletedDate)); Field(L("Duration"), Duration(sub.Duration));
            Field(L("Machine"), sub.ComputerName); Field(L("Comment"), sub.Comment); W("</dl>\n");
            Code(sub.ErrorMessage, CodeLanguage.ErrorMessage); Code(sub.StackTrace, CodeLanguage.StackTrace);
            foreach (AdoTestSubResult child in sub.SubResults) SubResult(child, Math.Min(6, headingLevel + 1));
            W("</section>\n");
        }

        private void Iteration(AdoTestIteration iteration)
        {
            W("<section class=\"iteration\" data-iteration=\"" + N(iteration.Id) + "\"><h5>"); T(L("Iterations") + " " + iteration.Id.ToString(Culture)); W("</h5>");
            W("<dl class=\"metadata-grid\">"); Field(L("Outcome"), iteration.Outcome); W("</dl>"); Code(iteration.ErrorMessage, CodeLanguage.ErrorMessage);
            if (iteration.Parameters.Count > 0)
            {
                Heading(6, M(AdoMessage.ReportParameters)); W("<dl class=\"metadata-grid\">");
                foreach (AdoTestIterationParameter parameter in iteration.Parameters) Field(parameter.Name, parameter.Value);
                W("</dl>\n");
            }
            foreach (AdoTestActionResult action in iteration.ActionResults)
            {
                W("<div class=\"action-result\"><dl class=\"metadata-grid\">");
                Field(L("ActionPath"), action.ActionPath); Field(L("StepIdentifier"), action.StepIdentifier); Field(L("Outcome"), action.Outcome);
                W("</dl>"); Code(action.ErrorMessage, CodeLanguage.ErrorMessage); W("</div>\n");
            }
            W("</section>\n");
        }

        private void AttachmentList(AdoTestFailure failure, AdoTestAttempt attempt)
        {
            if (attempt.Attachments.Count == 0) return;
            Heading(4, L("Attachments")); W("<ul class=\"attachment-list\">\n");
            foreach (AdoTestAttachment attachment in attempt.Attachments)
            {
                string anchor = Anchor(failure, attempt, attachment);
                W("<li id=\"" + anchor + "\"");
                if (attachment.DownloadStatus != AdoTestAttachmentStatus.NotRequested)
                    W(" data-download-status=\"" + attachment.DownloadStatus.ToString().ToLowerInvariant() + "\"");
                W(">");
                // Browser navigation uses Windows authentication to download the original, for every file type.
                W("<span class=\"attachment-name\">");
                Link(AdoWebLinks.TestResultAttachment(Collection, Project, attachment.RunId, attachment.ResultId, attachment.Id, attachment.SubResultId), attachment.FileName);
                if (attachment.Size.HasValue) { W(" "); Size(attachment.Size.Value, " class=\"attachment-size\""); }
                W("</span>");
                // GeneralAttachment is the default type of nearly every attachment, so only other types show.
                string? type = string.Equals(attachment.AttachmentType, "GeneralAttachment", StringComparison.OrdinalIgnoreCase) ? null : attachment.AttachmentType;
                if (attachment.Comment is not null || type is not null || attachment.SubResultId is not null)
                {
                    W("<dl class=\"metadata-grid\">"); Field(L("Comment"), attachment.Comment); Field(L("AttachmentType"), type);
                    Field(M(AdoMessage.ReportId), attachment.SubResultId); W("</dl>");
                }
                LocalAttachment(attachment, anchor);
                W("</li>\n");
            }
            W("</ul>\n");
        }

        // The previews a report shows are chosen before anything is written: the attachments of the
        // latest run first, then those of the other runs, each in the order the cards show them. One
        // is admitted while the total stays within the inline limit; one that does not fit is passed
        // over, and a later, smaller one can still fit. Each listing has its own anchor.
        private HashSet<string> Previews => previews ??= ChoosePreviews();

        private HashSet<string> ChoosePreviews()
        {
            HashSet<string> chosen = new(StringComparer.Ordinal);
            if (model.LocalAttachments is not { } limits) return chosen;
            IReadOnlyList<AdoTestRun> runs = AttemptGrouper.OrderRuns(model.Runs);
            int? latest = runs.Count > 0 ? runs[^1].Id : null;
            long total = 0;
            for (int pass = 0; pass < 2; pass++)
                foreach (AdoTestFailure failure in model.Failures)
                    foreach (AdoTestAttempt attempt in Groups(failure).SelectMany(static group => group.Attempts))
                        foreach (AdoTestAttachment attachment in attempt.Attachments)
                        {
                            if ((attachment.RunId == latest) != (pass == 0) || !Previewable(attachment, limits, out long length)
                                || total + length > limits.MaximumInlineTotalBytes) continue;
                            total += length;
                            chosen.Add(Anchor(failure, attempt, attachment));
                        }
            return chosen;
        }

        // Verified JSON or text that was downloaded and is small enough to show.
        private bool Previewable(AdoTestAttachment attachment, TestFailureLocalAttachments limits, out long length)
        {
            length = LocalFile(attachment)?.Length ?? 0;
            return length > 0 && length <= limits.MaximumInlineJsonBytes && attachment.DownloadStatus == AdoTestAttachmentStatus.Downloaded
                && attachment.Kind is AdoTestAttachmentKind.Json or AdoTestAttachmentKind.Text;
        }

        // Writes the local link, status notes and a collapsed preview of verified JSON or text. Local
        // names and hrefs are toolkit-generated; the remote name appears only as encoded text.
        private void LocalAttachment(AdoTestAttachment attachment, string anchor)
        {
            (string Href, string Name, long Length)? file = LocalFile(attachment);
            string? note = attachment.DownloadStatus switch
            {
                AdoTestAttachmentStatus.TooLarge => L("NotDownloadedTooLarge"),
                AdoTestAttachmentStatus.BudgetExceeded => L("NotDownloadedBudget"),
                AdoTestAttachmentStatus.Failed => L("DownloadFailed"),
                AdoTestAttachmentStatus.ContentMismatch => L("ContentMismatch"),
                _ => null,
            };
            if (file is null && note is null) return;
            bool preview = file is not null && attachment.DownloadStatus == AdoTestAttachmentStatus.Downloaded
                && attachment.Kind is AdoTestAttachmentKind.Json or AdoTestAttachmentKind.Text;
            TestFailureLocalAttachments? limits = model.LocalAttachments;
            if (preview && file!.Value.Length > limits!.MaximumInlineJsonBytes) { note = L("NotInlinedSize"); preview = false; }
            else if (preview && !Previews.Contains(anchor)) { note = L("NotInlinedBudget"); preview = false; }
            W("<div class=\"attachment-local\">");
            if (file is { } local)
            {
                W("<a class=\"local-file\" data-local-file href=\""); T(local.Href); W("\">"); T(L("LocalCopy"));
                W("</a> <code>"); T(local.Name); W("</code> "); Size(local.Length);
            }
            if (note is not null) { W("<p class=\"attachment-status\">"); T(note); W("</p>"); }
            W("</div>");
            if (!preview || file is not { } source) return;
            // Display only: replacement decoding with byte order mark detection, so UTF-16 logs read too.
            string text;
            using (StreamReader reader = new(Path.Combine(limits!.SourceFolder, source.Name), new UTF8Encoding(false, false), detectEncodingFromByteOrderMarks: true))
                text = reader.ReadToEnd();
            W("<details class=\"attachment-preview\"><summary>"); T(L("Preview")); W("</summary>");
            if (attachment.Kind == AdoTestAttachmentKind.Json)
            {
                // A failed format falls back to the lexer's plain tokens.
                JsonLexer.TryFormat(text, (int)Math.Min(int.MaxValue, limits.MaximumInlineJsonBytes), out string formatted);
                Code(formatted, CodeLanguage.Json);
            }
            else Code(text, CodeLanguage.Text);
            W("</details>");
        }

        private (string Href, string Name, long Length)? LocalFile(AdoTestAttachment attachment)
        {
            if (attachment.DownloadStatus is not (AdoTestAttachmentStatus.Downloaded or AdoTestAttachmentStatus.ContentMismatch)
                || attachment.LocalRelativePath is not { } path || model.LocalAttachments is not { } local) return null;
            int slash = path.LastIndexOf('/');
            string name = path[(slash + 1)..];
            if (slash < 0 || !string.Equals(path[..slash], local.FolderName, StringComparison.Ordinal)
                || !local.Files.TryGetValue(name, out long length)) return null;
            return (Uri.EscapeDataString(local.FolderName) + "/" + Uri.EscapeDataString(name), name, length);
        }

        // Bytes up to 1,024. Above that, kilobytes or megabytes with one decimal, and the exact
        // number of bytes as the title.
        private void Size(long bytes, string attributes = "")
        {
            string exact = F(AdoMessage.TestReportBytes, bytes);
            if (bytes <= 1024) { W("<span" + attributes + ">"); T(exact); W("</span>"); return; }
            double kilobytes = bytes / 1024d;
            // A value that would print as 1,024.0 KB is a megabyte.
            bool mega = Math.Round(kilobytes, 1, MidpointRounding.AwayFromZero) >= 1024;
            W("<span" + attributes + " title=\""); T(exact); W("\">");
            T(mega ? F(AdoMessage.TestReportMegabytes, kilobytes / 1024d) : F(AdoMessage.TestReportKilobytes, kilobytes)); W("</span>");
        }

        private void Code(string? text, CodeLanguage language)
        {
            if (string.IsNullOrEmpty(text)) return;
            W("<div class=\"code-section\"><div class=\"code-tools interactive\" data-enhance hidden>");
            Button("copy", L("Copy"), description: L(language switch
            {
                CodeLanguage.StackTrace => "StackTrace", CodeLanguage.Json => "Json", CodeLanguage.Text => "Text", _ => "ErrorMessage",
            }));
            Button("wrap", L("Wrap"), true);
            if (language == CodeLanguage.StackTrace) Button("framework", L("Framework"), true);
            W("</div>"); HighlightedCodeWriter.Write(writer, text, language, Culture); W("</div>\n");
        }

        // Every bug of the test with its title and state. Each one is open, except a bug that could
        // not be read: it shows its ID link and says so.
        private void BugList(IReadOnlyList<AdoTestBug> bugs)
        {
            if (!bugs.Any(b => b.Id > 0)) return;
            W("<div class=\"card-bugs\"><span class=\"strip-label\">"); T(L("BugList")); W("</span><ul class=\"bug-list\">");
            foreach (AdoTestBug bug in bugs.Where(b => b.Id > 0))
            {
                W("<li data-bug=\"" + N(bug.Id) + "\"" + (bug.IsOpen == true ? " data-open-bug" : "") + ">");
                BugChip(bug); BugText(bug); W("</li>");
            }
            W("</ul></div>\n");
        }

        private void TestCaseHeading(AdoTestCaseLink? testCase)
        {
            if (testCase is not { Id: > 0 }) return;
            W("<span class=\"test-case-link\">");
            Link(AdoWebLinks.WorkItem(Collection, Project, testCase.Id), L("TestCase") + " #" + testCase.Id.ToString(Culture));
            if (testCase.IsResolved && testCase.Title is not null) { W(" <span class=\"test-case-title\">"); T(testCase.Title); W("</span>"); }
            if (testCase.IsResolved && testCase.State is not null) { W(" <span class=\"test-case-state\">"); T(testCase.State); W("</span>"); }
            W("</span>");
        }

        // The build's runs with what each one ran and holds, then the run history as a chart, as a
        // table of builds and as a table of tests.
        private void Runs()
        {
            W("<section class=\"view\" id=\"runs\" data-view>\n"); Heading(2, L("RunsAndHistory"));
            // The history comes first: how this build compares with the ones before it.
            W("<section class=\"history-panel\" id=\"history\">\n"); Heading(3, L("History"));
            RunHistoryChart.Write(writer, model.History, Collection, Project, Culture, model.GeneratedAt.Offset); W("\n</section>\n");
            // Runs of one group sit together, in attempt order; the name columns already say the group.
            IReadOnlyList<AdoTestRun> ordered = AttemptGrouper.OrderRuns(model.Runs);
            IReadOnlyList<AdoTestRun> runs = [.. ordered.Select((run, order) => (Run: run, Order: order))
                .OrderBy(item => Grouping.GroupOf(item.Run.Id) ?? int.MaxValue).ThenBy(item => item.Order).Select(item => item.Run)];
            if (runs.Count > 0)
            {
                Heading(3, L("TestRuns"));
                bool stage = runs.Any(r => PipelineName(r.StageName) is not null), job = runs.Any(r => PipelineName(r.PhaseName) is not null),
                    instance = runs.Any(r => PipelineName(r.JobName) is not null);
                // The state says something only when a run has not completed; otherwise every row repeats it.
                bool state = runs.Any(static r => !string.Equals(r.State, "Completed", StringComparison.OrdinalIgnoreCase));
                // Only the attempt levels that some run has. The heading names them, so a lone number is
                // never read as another level's attempt; a run without one of them shows a dash there.
                (AdoMessage Name, Func<AdoTestRun, int?> Of)[] levels = [.. new (AdoMessage Name, Func<AdoTestRun, int?> Of)[]
                {
                    (AdoMessage.TestReportStageLevel, static r => r.StageAttempt), (AdoMessage.TestReportJobLevel, static r => r.PhaseAttempt),
                    (AdoMessage.TestReportInstanceLevel, static r => r.PipelineAttempt),
                }.Where(level => runs.Any(run => level.Of(run) is not null))];
                // The latest run is the one whose larger attachments are downloaded by default.
                int latest = ordered[^1].Id;
                int span = 9 + (stage ? 1 : 0) + (job ? 1 : 0) + (instance ? 1 : 0) + (levels.Length > 0 ? 1 : 0) + (state ? 1 : 0);
                W("<div class=\"table-scroll\"><table class=\"runs-table\"><thead><tr>");
                ColumnHead(L("Run")); ColumnHead(M(AdoMessage.ReportId), numeric: true);
                if (stage) ColumnHead(L("Stage"));
                if (job) ColumnHead(L("Job"));
                if (instance) ColumnHead(L("Instance"));
                if (levels.Length > 0) ColumnHead(F(AdoMessage.TestReportAttemptLevels, string.Join(" / ", levels.Select(level => M(level.Name)))));
                ColumnHead(L("Started")); ColumnHead(L("Duration"), numeric: true);
                if (state) ColumnHead(L("State"));
                ColumnHead(L("Tests"), numeric: true); ColumnHead(L("Passed"), numeric: true); ColumnHead(L("Failed"), numeric: true);
                ColumnHead(L("ReportedTests"), numeric: true); ColumnHead(L("Attachments"));
                W("</tr></thead>\n");
                // A grouped build has one row group per pipeline group, headed by its name.
                bool started = false;
                int? current = null;
                foreach (AdoTestRun run in runs)
                {
                    int? group = Grouping.GroupOf(run.Id);
                    if (!started || (Grouping.IsGrouped && group != current))
                    {
                        if (started) W("</tbody>\n");
                        W("<tbody>\n");
                        started = true;
                        current = group;
                        if (Grouping.IsGrouped)
                        {
                            W("<tr class=\"group-heading\"><th scope=\"rowgroup\" colspan=\"" + N(span) + "\">"); T(GroupLabel(group)); W(" <span class=\"group-runs\">");
                            T(F(AdoMessage.TestReportLabelValue, L("TestRuns"), runs.Count(other => Grouping.GroupOf(other.Id) == group).ToString(Culture))); W("</span></th></tr>\n");
                        }
                    }
                    // The window applies to listed attachments only.
                    bool outside = model.AttachmentsListed && !model.AttachmentRunIds.Contains(run.Id);
                    W("<tr data-run=\"" + N(run.Id) + "\"" + (run.Id == latest ? " data-latest-run" : "") + (outside ? " class=\"outside-window\"" : "")
                        + "><td class=\"col-run\"><span class=\"cell-split\">");
                    Link(AdoWebLinks.TestRun(Collection, Project, run.Id), run.Name.Length > 0 ? run.Name : run.Id.ToString(Culture));
                    // At the end of the cell, so that it lines up from row to row.
                    if (run.Id == latest) { W(" <span class=\"latest-run\">"); T(L("LatestRun")); W("</span>"); }
                    W("</span></td>");
                    Cell(run.Id.ToString(Culture), numeric: true);
                    if (stage) Cell(PipelineName(run.StageName));
                    if (job) Cell(PipelineName(run.PhaseName));
                    if (instance) Cell(PipelineName(run.JobName));
                    if (levels.Length > 0) Cell(string.Join(" / ", levels.Select(level => level.Of(run)?.ToString(Culture) ?? "–")));
                    Cell(Date(run.StartedDate)); Cell(RunDuration(run), numeric: true);
                    if (state) Cell(run.State);
                    Cell(run.TotalTests?.ToString(Culture), numeric: true); CountCell(run.PassedTests, AdoTestHistoryOutcome.Passed);
                    // Empty when the server sent no per-outcome statistics: an absent count is not zero.
                    CountCell(run.OutcomeCounts.Count == 0 ? null : run.OutcomeCounts.Where(static pair => OutcomeClassifier.Classify(pair.Key) == AdoTestOutcomeClass.Failure)
                        .Sum(static pair => (long)pair.Value), AdoTestHistoryOutcome.Failed);
                    Cell(model.Failures.Count(f => f.Attempts.Any(a => a.RunId == run.Id)).ToString(Culture), numeric: true);
                    AdoTestAttachment[] listed = [.. model.Failures.SelectMany(f => f.Attempts).SelectMany(a => a.Attachments).Where(a => a.RunId == run.Id)
                        .DistinctBy(static a => (a.ResultId, a.SubResultId, a.Id))];
                    Cell(!model.AttachmentsListed ? L("RunAttachmentsNotListed") : outside ? L("OutsideWindow")
                        : F(AdoMessage.TestReportRunAttachmentCounts, listed.Length, listed.Count(a => LocalFile(a) is not null)));
                    W("</tr>\n");
                }
                W("</tbody></table></div>\n");
            }
            W("<p class=\"window-note\">");
            T(model.AttachmentsListed ? F(AdoMessage.TestReportWindowNote, Date(model.AttachmentWindowStart)!, model.OmittedAttachmentCount) : L("AttachmentsNotListedNote"));
            W("</p>\n");
            HistoryByTest();
            W("</section>\n");
        }

        // h:mm:ss, the same in every culture; null when the run has no start, no end, or ends before it starts.
        private static string? RunDuration(AdoTestRun run) =>
            run.CompletedDate - run.StartedDate is { } elapsed && elapsed >= TimeSpan.Zero
                ? ((long)elapsed.TotalHours).ToString(CultureInfo.InvariantCulture) + elapsed.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture) : null;

        // One row per reported test with its outcome in every build of the history, oldest first, and
        // whether it is new or since when it fails. The cards hold the same cells one test at a time;
        // here they can be compared across tests.
        private void HistoryByTest()
        {
            if (model.Failures.Count == 0 || model.History.Count == 0) return;
            Heading(3, L("HistoryByTest"));
            W("<div class=\"table-scroll\"><table class=\"failure-table history-by-test\">\n<thead><tr><th scope=\"col\">#</th>");
            ColumnHead(L("Test")); ColumnHead(L("Class"));
            foreach (AdoBuildTestSummary build in model.History) { W("<th scope=\"col\" class=\"col-build\">"); T(build.BuildNumber); W("</th>"); }
            ColumnHead(L("Trend"), css: "col-trend");
            W("</tr></thead>\n<tbody>\n");
            foreach (AdoTestFailure failure in model.Failures)
            {
                string anchor = Anchor(failure);
                W("<tr data-index-for=\"" + anchor + "\">"); Number(failure); W("<td class=\"col-test\"><a href=\"#" + anchor + "\">");
                TestName(failure); W("</a></td><td class=\"col-class\">");
                if (AttemptGrouper.ClassName(failure.TestName) is { } type) { W("<span class=\"class-name\" title=\""); T(type); W("\">"); T(type); W("</span>"); }
                W("</td>");
                // A result without an automated name has no history cells.
                foreach (AdoBuildTestSummary build in model.History)
                {
                    W("<td class=\"col-build\">");
                    if (failure.History.FirstOrDefault(entry => entry.BuildId == build.BuildId) is { } cell) Glyph(cell.Outcome);
                    else W("<span class=\"text-muted\">—</span>");
                    W("</td>");
                }
                W("<td class=\"col-trend\">"); Trend(failure); W("</td></tr>\n");
            }
            W("</tbody></table></div>\n");
        }

        // When and where the report was made, under every view, then the keys the script answers to,
        // which the band leaves out to stay short.
        private void Footer()
        {
            W("<footer class=\"report-footer\"><dl class=\"secondary-line\">");
            Field(M(AdoMessage.ReportGeneratedAt), Date(model.GeneratedAt)); Field(M(AdoMessage.ReportToolkitVersion), model.ToolkitVersion);
            Field(M(AdoMessage.ReportServer), Collection.GetLeftPart(UriPartial.Authority)); Field(M(AdoMessage.ReportCollection), Collection.AbsolutePath);
            Field(M(AdoMessage.ReportProject), Project); W("</dl>");
            W("<p class=\"interactive keyboard-hint\" data-enhance hidden>"); T(L("NavigationHint")); W("</p></footer>\n");
        }

        private void ColumnHead(string label, bool numeric = false, string? css = null)
        { W("<th scope=\"col\"" + (numeric ? " class=\"num\"" : css is null ? "" : " class=\"" + css + "\"") + ">"); T(label); W("</th>"); }

        private void Cell(string? value, bool numeric = false) { W(numeric ? "<td class=\"num\">" : "<td>"); T(value); W("</td>"); }

        // A count of passed or failed tests with its status's glyph and colour, muted at zero, empty
        // when the server sent none.
        private void CountCell(long? count, AdoTestHistoryOutcome status)
        {
            W("<td class=\"num\">");
            if (count == 0) W("<span class=\"text-muted\">0</span>");
            else if (count is long value)
            {
                W("<span class=\"run-count status-" + StatusPresentation.Css(status) + "\"><span aria-hidden=\"true\">" + StatusPresentation.Glyph(status) + "</span> ");
                T(value.ToString(Culture)); W("</span>");
            }
            W("</td>");
        }

        private void Diagnostics()
        {
            if (!HasDiagnostics) return;
            W("<section class=\"view\" id=\"diagnostics\" data-view>\n<h2 class=\"section-heading\">"); T(M(AdoMessage.ReportDiagnostics));
            // Errors, then warnings, then information; the sort keeps the order within each.
            AdoDiagnostic[] ordered = [.. model.Diagnostics.OrderByDescending(static diagnostic => diagnostic.Severity)];
            foreach (IGrouping<AdoDiagnosticSeverity, AdoDiagnostic> severity in ordered.GroupBy(static diagnostic => diagnostic.Severity))
            {
                W(" <span class=\"diagnostic-count\" data-severity=\"" + severity.Key.ToString().ToLowerInvariant() + "\">"); T(L(severity.Key.ToString()));
                W(" <strong>"); T(severity.Count().ToString(Culture)); W("</strong></span>");
            }
            W("</h2>\n");
            if (ordered.Length > 0)
            {
                W("<ul class=\"diagnostic-list\">\n");
                foreach (AdoDiagnostic diagnostic in ordered)
                {
                    W("<li data-severity=\"" + diagnostic.Severity.ToString().ToLowerInvariant() + "\" data-diagnostic=\""); T(diagnostic.Code);
                    W("\"><span class=\"diagnostic-severity\">"); T(L(diagnostic.Severity.ToString())); W("</span> <code>"); T(diagnostic.Code);
                    W("</code> <span class=\"diagnostic-message\">"); T(diagnostic.Message); W("</span></li>\n");
                }
                W("</ul>\n");
            }
            W("</section>\n");
        }

        private void Fields(string label, IReadOnlyDictionary<string, object?> fields)
        {
            if (fields.Count == 0) return;
            Heading(4, label); W("<dl class=\"metadata-grid\">");
            foreach ((string key, object? value) in fields.OrderBy(pair => pair.Key, StringComparer.Ordinal)) Field(key, value);
            W("</dl>\n");
        }

        // A long value, such as a comment or the JSON of a custom field, takes a whole row of the grid.
        private void Field(string label, object? value)
        {
            if (value is null) return;
            string? text = FieldText(value, Culture);
            W(text is { Length: > WideField } || text?.Contains('\n', StringComparison.Ordinal) == true ? "<div class=\"wide\"><dt>" : "<div><dt>");
            T(label); W("</dt><dd>"); T(text); W("</dd></div>");
        }

        private void FieldLink(string label, Uri uri, string text)
        { W("<div><dt>"); T(label); W("</dt><dd>"); Link(uri, text); W("</dd></div>"); }

        private void Link(Uri uri, string text)
        { W("<a rel=\"noreferrer\" href=\""); T(uri.AbsoluteUri); W("\">"); T(text); W("</a>"); }

        private Uri Result(int run, int result) => AdoWebLinks.BuildTestResult(Collection, Project, model.Build.Id, run, result);

        // The server's outcome shows only when it adds to the badge, such as Timeout or Aborted.
        private void Outcome(string outcome, AdoTestOutcomeClass outcomeClass)
        {
            StatusPresentation.Write(writer, Status(outcomeClass), Culture);
            if (OutcomeText(outcome, outcomeClass) is { } text) { W(" <span class=\"attempt-outcome\">"); T(text); W("</span>"); }
        }

        private string? OutcomeText(string outcome, AdoTestOutcomeClass outcomeClass)
        {
            string? plain = outcomeClass switch { AdoTestOutcomeClass.Pass => "Passed", AdoTestOutcomeClass.Failure => "Failed", _ => null };
            return string.Equals(outcome, plain, StringComparison.OrdinalIgnoreCase)
                || string.Equals(outcome, StatusPresentation.Label(Status(outcomeClass), Culture), StringComparison.Ordinal) ? null : outcome;
        }

        private void Button(string action, string label, bool toggle = false, string? description = null, bool detailsOnly = false)
        {
            W("<button type=\"button\" class=\"interactive\" data-enhance hidden data-action=\"" + action + "\"" + (detailsOnly ? " data-details-only" : ""));
            if (toggle) W(" aria-pressed=\"false\"");
            if (description is not null) { W(" aria-label=\""); T(label + " — " + description); W("\""); }
            W(">");
            if (toggle) W("<span class=\"toggle-off\" aria-hidden=\"true\">○</span><span class=\"toggle-on\" aria-hidden=\"true\">✓</span>");
            T(label); W("</button>");
        }

        private void Toggle(string name, string label, bool enabled)
        { W("<label><input type=\"checkbox\" data-toggle=\"" + name + "\"" + (enabled ? " checked" : "") + ">"); T(label); W("</label>\n"); }
    }
}
