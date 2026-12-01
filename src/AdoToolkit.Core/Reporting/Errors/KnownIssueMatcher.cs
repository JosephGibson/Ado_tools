using System.Text.RegularExpressions;
using AdoToolkit.Core.Configuration;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.Errors;

// Which work items name an error, and which open bugs track the tests whose primary error it is.
// An entry of reporting.knownIssues names an error that has one of its signatures, or one of whose
// messages its patterns match where a rule's patterns are tried; a work item that the set holds names
// an error one of whose signatures its title or one of its tags holds. A signature names one wording,
// so an error that pairing joined matches through either of its signatures, and a work item that
// holds the signature of one wording only does not match a build that shows the other alone.
internal static partial class KnownIssueMatcher
{
    // The work items that name each error, in the order of classes, each list in ID order.
    internal static IReadOnlyList<IReadOnlyList<ErrorKnownIssue>> Of(IReadOnlyList<ErrorClass> classes, IReadOnlyList<ErrorProfile> profiles,
        IReadOnlyList<AdoTestFailure> tests, Binder binder)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(binder);
        // The distinct messages of each error, which its patterns are tried on.
        Dictionary<int, HashSet<string>> messages = [];
        foreach (ErrorProfile profile in profiles)
            foreach (ErrorProfileEntry entry in profile.Entries)
            {
                if (!messages.TryGetValue(entry.Class.Id, out HashSet<string>? texts)) messages[entry.Class.Id] = texts = new(StringComparer.Ordinal);
                foreach (int number in entry.Attempts)
                    if (tests[profile.Test].Attempts.FirstOrDefault(attempt => attempt.Number == number)?.ErrorMessage is { } message) texts.Add(message);
            }
        return [.. classes.Select(error => binder.Bind(error.Signatures,
            messages.TryGetValue(error.Id, out HashSet<string>? texts) ? texts.Select(static text => (text, ErrorText.ReadsWhole(text))) : []))];
    }


    // The open bugs of the tests whose primary error an error is, each with how many of those tests
    // it tracks, in ID order: the tests' links say nothing of which of their errors a bug tracks. A
    // bug that could not be read is not known to be open, as for HasOpenBug.
    internal static IReadOnlyList<(AdoTestBug Bug, int Tests)> Tracked(IEnumerable<AdoTestFailure> primaryTests)
    {
        ArgumentNullException.ThrowIfNull(primaryTests);
        return [.. primaryTests.SelectMany(static test => test.Bugs.Where(static bug => bug.IsOpen == true).DistinctBy(static bug => bug.Id))
            .GroupBy(static bug => bug.Id).OrderBy(static group => group.Key).Select(static group => (group.First(), group.Count()))];
    }

    internal static AdoKnownIssueStatus Status(IReadOnlyList<ErrorKnownIssue> known, IReadOnlyList<(AdoTestBug Bug, int Tests)> tracked) =>
        known.Count > 0 ? AdoKnownIssueStatus.Known : tracked.Count > 0 ? AdoKnownIssueStatus.Tracked : AdoKnownIssueStatus.None;

    // The signatures that a title or a tag holds, in lower case, of any scheme.
    internal static IEnumerable<string> SignaturesIn(string? text) =>
        string.IsNullOrEmpty(text) ? [] : SignatureText().Matches(text).Select(static match => match.Value.ToLowerInvariant());

    // The map's entries and the set's work items, ready to bind errors: made once for a report.
    internal sealed class Binder
    {
        private readonly Dictionary<string, List<int>> bySignature = new(StringComparer.Ordinal);
        private readonly List<(int Id, ErrorRule Rule)> patterns = [];
        private readonly Dictionary<int, AdoTestBug> workItems = [];
        private readonly Dictionary<string, IReadOnlyList<string>> lines = new(StringComparer.Ordinal);
        private readonly DateTimeOffset? queued;

        internal Binder(ErrorTriageInput input)
        {
            queued = input.QueueTime;
            foreach (KnownIssueOptions entry in input.KnownIssues)
            {
                foreach (string signature in entry.Signatures) Add(signature, entry.WorkItem);
                if (entry.Patterns.Count > 0) patterns.Add((entry.WorkItem, new ErrorRule("#" + entry.WorkItem.ToString(CultureInfo.InvariantCulture), entry.Patterns, false)));
            }
            foreach (AdoTestBug item in input.WorkItems)
            {
                if (!workItems.TryAdd(item.Id, item)) continue;
                foreach (string signature in SignaturesIn(item.Title).Concat(item.Tags.SelectMany(SignaturesIn))) Add(signature, item.Id);
            }
        }

        private void Add(string signature, int id)
        {
            if (!bySignature.TryGetValue(signature, out List<int>? ids)) bySignature[signature] = ids = [];
            if (!ids.Contains(id)) ids.Add(id);
        }

        internal IReadOnlyList<ErrorKnownIssue> Bind(IEnumerable<string> signatures, IEnumerable<(string Message, bool Whole)> messages)
        {
            SortedSet<int> ids = [];
            foreach (string signature in signatures)
                if (bySignature.TryGetValue(signature, out List<int>? found)) ids.UnionWith(found);
            if (patterns.Count > 0)
                foreach ((string message, bool whole) in messages)
                {
                    IReadOnlyList<string> tried = Lines(message, whole);
                    foreach ((int id, ErrorRule rule) in patterns)
                        if (!ids.Contains(id) && rule.Matches(tried)) ids.Add(id);
                }
            return [.. ids.Select(id => workItems.GetValueOrDefault(id) is { } bug
                ? new ErrorKnownIssue { Id = id, Bug = bug, ClosedBeforeBuild = bug is { IsOpen: false, ClosedDate: { } closed } && queued is { } time && closed < time }
                : new ErrorKnownIssue { Id = id })];
        }

        private IReadOnlyList<string> Lines(string message, bool whole)
        {
            string memo = (whole ? "w" : "p") + message;
            if (!lines.TryGetValue(memo, out IReadOnlyList<string>? found)) lines[memo] = found = ErrorForms.RuleLines(ErrorText.ScannedLines(message), whole);
            return found;
        }
    }

    [GeneratedRegex(@"(?<![0-9A-Za-z])[Ee][1-9][0-9]{0,3}-[0-9A-Fa-f]{16}(?![0-9A-Za-z])", RegexOptions.CultureInvariant)]
    private static partial Regex SignatureText();
}
