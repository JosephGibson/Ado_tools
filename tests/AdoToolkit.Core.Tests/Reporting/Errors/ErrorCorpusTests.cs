using System.Text.Json;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Reporting.Errors;

// The triage corpus: synthetic failed attempts, each with the group that a reader wants, classified as
// a report classifies one build, with the built-in rules only. Its row measures how far By error is
// from the groups wanted: the groups made, the causes split over several groups and the extra groups
// that makes, the groups that mix causes and the causes they hide, and the attempts wanted under
// Generic errors that are not. Each classifier fix pins the row it measures.
public sealed class ErrorCorpusTests
{
    private static readonly Uri Collection = new("https://ado.example.test/Collection/");

    // The row of the latest fix, measured: groups, causes split, extra groups, mixed groups, causes
    // hidden, generic errors missed. Before the fixes: 53, 13, 21, 12, 13, 16. C-1, setup wrappers:
    // 44, 12, 12, 12, 13, 10. C-2, inner exceptions: 44, 11, 11, 11, 12, 7. C-6, containers: 47, 11,
    // 11, 8, 9, 7. C-10, values of several lines: 47, 10, 10, 7, 8, 7. C-3, the driver before the
    // refusal: 47, 9, 9, 6, 7, 7. C-4, four rules: 44, 6, 6, 6, 7, 0. C-5, text keys: 40, 2, 2, 6, 7, 0.
    // C-7, bare values located: 44, 2, 2, 3, 3, 0. C-8, default messages: 47, 2, 2, 0, 0, 0. C-9,
    // declared languages: 45, 0, 0, 0, 0, 0, the groups wanted.
    private static readonly Row Latest = new(45, 0, 0, 0, 0, 0);

    // The corpus records what the classifier gave when it was written, and the row that measures it.
    [Fact]
    public void TheCorpusRecordsTheRowOfWhatItRecords()
    {
        Corpus corpus = Corpus.Read();
        Assert.Equal(72, corpus.Attempts.Count);
        Assert.Equal(corpus.Attempts.Count, corpus.Attempts.Select(static attempt => attempt.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(45, corpus.Attempts.Select(static attempt => attempt.Cause).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(corpus.Recorded, Measure(corpus.Attempts, static attempt => (attempt.Today.Group, attempt.Today.Generic)));
        Assert.Equal(16, corpus.Attempts.Count(static attempt => attempt.Symptom == "C"));
    }

    // On a difference, the message names the causes split, the groups mixed and the generic errors
    // missed, by attempt.
    [Fact]
    public void TheRowIsThatOfTheLatestFix()
    {
        Corpus corpus = Corpus.Read();
        Dictionary<string, Placement> placed = Classify(corpus);
        Row measured = Measure(corpus.Attempts, attempt => (placed[attempt.Id].Group, placed[attempt.Id].Generic));
        string Group(CorpusAttempt attempt) => attempt.Scenario + "|" + placed[attempt.Id].Group.ToString(CultureInfo.InvariantCulture);
        IEnumerable<string> split = corpus.Attempts.GroupBy(static attempt => attempt.Cause, StringComparer.Ordinal)
            .Where(cause => cause.Select(Group).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(cause => "split " + cause.Key + ": " + string.Join(", ", cause.Select(attempt => attempt.Id + "@" + Group(attempt))));
        IEnumerable<string> mixed = corpus.Attempts.GroupBy(Group, StringComparer.Ordinal)
            .Where(static group => group.Select(static attempt => attempt.Cause).Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(static group => "mixed " + group.Key + ": " + string.Join(", ", group.Select(static attempt => attempt.Id + "=" + attempt.Expect)));
        IEnumerable<string> missed = corpus.Attempts.Where(attempt => attempt.Generic && !placed[attempt.Id].Generic).Select(static attempt => "missed " + attempt.Id);
        Assert.True(measured == Latest, "Measured " + measured + "\n" + string.Join('\n', split.Concat(mixed).Concat(missed)));
        Assert.DoesNotContain(corpus.Attempts, attempt => placed[attempt.Id].Generic && !attempt.Generic);
    }

    // With every fix, each attempt is in the group wanted: two attempts share a group exactly when
    // they are wanted in one, a generic error is generic, and its rule is the one wanted.
    [Fact]
    public void EveryAttemptIsInTheGroupWanted()
    {
        Corpus corpus = Corpus.Read();
        Dictionary<string, Placement> placed = Classify(corpus);
        foreach (IGrouping<string, CorpusAttempt> scenario in corpus.Attempts.GroupBy(static attempt => attempt.Scenario))
        {
            Dictionary<string, int> groupOfCause = new(StringComparer.Ordinal);
            Dictionary<int, string> causeOfGroup = [];
            foreach (CorpusAttempt attempt in scenario)
            {
                int group = placed[attempt.Id].Group;
                Assert.Equal(group, groupOfCause.TryAdd(attempt.Cause, group) ? group : groupOfCause[attempt.Cause]);
                Assert.Equal(attempt.Cause, causeOfGroup.TryAdd(group, attempt.Cause) ? attempt.Cause : causeOfGroup[group]);
                Assert.Equal(attempt.Generic, placed[attempt.Id].Generic);
                if (attempt.Generic) Assert.Equal(attempt.Expect, placed[attempt.Id].Rule);
            }
        }
    }

    // The controls hold what no fix may change: two of them share a group exactly when they are wanted
    // in one, and a generic one keeps its rule.
    [Fact]
    public void TheControlsHoldWhatMustNotChange()
    {
        Corpus corpus = Corpus.Read();
        Dictionary<string, Placement> placed = Classify(corpus);
        CorpusAttempt[] controls = [.. corpus.Attempts.Where(static attempt => attempt.Symptom == "C")];
        foreach (CorpusAttempt first in controls)
        {
            foreach (CorpusAttempt second in controls)
                Assert.True(string.Equals(first.Cause, second.Cause, StringComparison.Ordinal) == (first.Scenario == second.Scenario && placed[first.Id].Group == placed[second.Id].Group),
                    first.Id + " and " + second.Id);
            Assert.Equal(first.Generic, placed[first.Id].Generic);
            if (first.Generic) Assert.Equal(first.Expect, placed[first.Id].Rule);
        }
    }

    // The stages of the grouped scenarios, declared as the team declares its own in
    // reporting.groupLanguages.
    private static readonly GroupLanguageOptions Languages = new() { English = ["Tests_EN"], French = ["Tests_FR"] };

    // Each scenario is one build: its tests in the order they first appear, each attempt numbered in
    // the order listed, classified with the built-in rules and the declared languages. An attempt's
    // group is the number of its error in the scenario.
    private static Dictionary<string, Placement> Classify(Corpus corpus)
    {
        Dictionary<string, Placement> placed = new(StringComparer.Ordinal);
        foreach (IGrouping<string, CorpusAttempt> scenario in corpus.Attempts.GroupBy(static attempt => attempt.Scenario))
        {
            string[] names = [.. scenario.Select(static attempt => attempt.Test).Distinct(StringComparer.Ordinal)];
            AdoTestFailure[] failures = [.. names.Select((name, index) => new AdoTestFailure
            {
                Ordinal = index + 1, ShortName = name[(name.LastIndexOf('.') + 1)..], TestName = name, Classification = AdoTestFailureClassification.Failed,
                CollectionUri = Collection,
                Attempts = [.. scenario.Where(attempt => attempt.Test == name).Select(static (attempt, number) => new AdoTestAttempt
                {
                    Number = number + 1, RunId = attempt.Run, ResultId = 100 + number, Outcome = "Failed", OutcomeClass = AdoTestOutcomeClass.Failure,
                    ErrorMessage = attempt.Message, StackTrace = attempt.Trace,
                })],
            })];
            ErrorClassification result = ErrorClassifier.Classify(failures, PipelineGrouping.Create(corpus.Runs[scenario.Key]), BuiltInErrorRules.All, Languages);
            foreach (CorpusAttempt attempt in scenario)
            {
                int test = Array.IndexOf(names, attempt.Test);
                int number = scenario.Where(other => other.Test == attempt.Test).TakeWhile(other => other.Id != attempt.Id).Count() + 1;
                ErrorClass error = result.Profiles[test].Entries.Single(entry => entry.Attempts.Contains(number)).Class;
                placed[attempt.Id] = new Placement(error.Id, error.IsGeneric, error.Rule?.BuiltInId);
            }
        }
        return placed;
    }

    // The row of a placement: each scenario's groups are its own.
    private static Row Measure(List<CorpusAttempt> attempts, Func<CorpusAttempt, (int Group, bool Generic)> place)
    {
        (CorpusAttempt Attempt, string Group, bool Generic)[] placed = [.. attempts.Select(attempt =>
        {
            (int group, bool generic) = place(attempt);
            return (attempt, attempt.Scenario + "|" + group.ToString(CultureInfo.InvariantCulture), generic);
        })];
        int[] groupsPerCause = [.. placed.GroupBy(static entry => entry.Attempt.Cause, StringComparer.Ordinal)
            .Select(static cause => cause.Select(static entry => entry.Group).Distinct(StringComparer.Ordinal).Count())];
        int[] causesPerGroup = [.. placed.GroupBy(static entry => entry.Group, StringComparer.Ordinal)
            .Select(static group => group.Select(static entry => entry.Attempt.Cause).Distinct(StringComparer.Ordinal).Count())];
        return new Row(
            causesPerGroup.Length,
            groupsPerCause.Count(static count => count > 1), groupsPerCause.Sum(static count => count - 1),
            causesPerGroup.Count(static count => count > 1), causesPerGroup.Sum(static count => count - 1),
            placed.Count(static entry => entry.Attempt.Generic && !entry.Generic));
    }

    private sealed record Row(int Groups, int CausesSplit, int ExtraGroups, int MixedGroups, int CausesHidden, int GenericMissed);

    private sealed record Placement(int Group, bool Generic, string? Rule);

    // A cause is a wanted group, which is unique within its scenario.
    private sealed record CorpusAttempt(string Scenario, string Id, string Symptom, string? Fix, string Expect, bool Generic, string Test, int Run, string Message,
        string? Trace, Placement Today)
    {
        internal string Cause => Scenario + "|" + Expect;
    }

    private sealed class Corpus
    {
        internal required List<CorpusAttempt> Attempts { get; init; }
        internal required Dictionary<string, AdoTestRun[]> Runs { get; init; }
        internal required Row Recorded { get; init; }

        internal static Corpus Read()
        {
            using JsonDocument document = JsonDocument.Parse(ParserFixture.Read("Errors/triage-corpus.json"));
            JsonElement root = document.RootElement, measured = root.GetProperty("measured");
            List<CorpusAttempt> attempts = [];
            Dictionary<string, AdoTestRun[]> runs = new(StringComparer.Ordinal);
            foreach (JsonElement scenario in root.GetProperty("scenarios").EnumerateArray())
            {
                string name = scenario.GetProperty("name").GetString()!;
                runs[name] = [.. scenario.GetProperty("runs").EnumerateArray().Select(static run => new AdoTestRun
                {
                    Id = run.GetProperty("id").GetInt32(), Name = run.GetProperty("name").GetString()!, BuildId = 401, State = "Completed",
                    StageName = run.GetProperty("stage").GetString(), TeamProject = "Shop", CollectionUri = Collection,
                    StartedDate = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero).AddMinutes(run.GetProperty("id").GetInt32()),
                })];
                foreach (JsonElement attempt in scenario.GetProperty("attempts").EnumerateArray())
                {
                    JsonElement today = attempt.GetProperty("today");
                    attempts.Add(new CorpusAttempt(name, attempt.GetProperty("id").GetString()!, attempt.GetProperty("symptom").GetString()!,
                        attempt.GetProperty("fix").GetString(), attempt.GetProperty("expect").GetString()!, attempt.GetProperty("generic").GetBoolean(),
                        attempt.GetProperty("test").GetString()!, attempt.GetProperty("run").GetInt32(), attempt.GetProperty("message").GetString()!,
                        attempt.GetProperty("trace").GetString(),
                        new Placement(today.GetProperty("group").GetInt32(), today.GetProperty("generic").GetBoolean(), today.GetProperty("rule").GetString())));
                }
            }
            Assert.Equal(0, measured.GetProperty("genericWrong").GetInt32());
            return new Corpus
            {
                Attempts = attempts, Runs = runs,
                Recorded = new Row(measured.GetProperty("groups").GetInt32(), measured.GetProperty("causesSplit").GetInt32(), measured.GetProperty("extraGroups").GetInt32(),
                    measured.GetProperty("mixedGroups").GetInt32(), measured.GetProperty("causesHidden").GetInt32(), measured.GetProperty("genericMissed").GetInt32()),
            };
        }
    }
}
