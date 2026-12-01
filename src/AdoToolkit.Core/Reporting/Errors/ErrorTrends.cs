using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Reporting.Errors;

// The trend of each error over the builds of the history, and the errors of earlier builds that this
// build is known to be without. An earlier build is known by its listing alone: the start of each
// failed result's message, and the frames of the test's own code that its trace gave (V-44), read as
// an attempt is. An error is present in a build when a start of it reads as one of its forms. A form
// that holds the test's own frame needs the same frame when both sides have one, as within a build,
// and one of the error's own tests when either side has none, since one text at two places is two
// errors. An error is absent from a build when at least one of its tests ran there and none had it,
// every one that failed having its messages listed whole; otherwise its presence is unknown. A
// listing has no pairing, so two wordings are one error across builds only when this build paired
// them. Only the builds where an error's presence is known decide its status.
internal static class ErrorTrends
{
    internal static (IReadOnlyList<ErrorTrend> Trends, IReadOnlyList<EarlierError> Earlier) Of(IReadOnlyList<AdoTestFailure> failures,
        IReadOnlyList<ErrorProfile> profiles, IReadOnlyList<ErrorClass> classes, ErrorTriageInput input,
        Func<IReadOnlyList<string>, string?, bool, ErrorSignature> read, KnownIssueMatcher.Binder binder)
    {
        ArgumentNullException.ThrowIfNull(failures);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(binder);
        // The builds before the current one, oldest first; nothing is known without a current build.
        int current = -1;
        for (int index = 0; index < input.Builds.Count; index++)
            if (input.Builds[index].IsCurrent) { current = index; break; }
        if (current < 0)
            return ([.. classes.Select(static _ => new ErrorTrend { Status = AdoErrorTrend.Unknown, Builds = [] })], []);
        AdoBuildTestSummary[] builds = [.. input.Builds.Take(current + 1)];
        // The reported tests, then the tests of earlier builds that do not fail in this one.
        Test[] tests = [.. failures.Select(static failure => new Test(failure.TestName ?? failure.Title ?? failure.ShortName, failure.Storage, failure.History)),
            .. input.HistoryTests.Select(static test => new Test(test.Name, test.Storage, test.History))];
        int reported = failures.Count;

        // The tests of each error in this build, and the forms that a reading can match.
        HashSet<int>[] own = [.. classes.Select(static _ => new HashSet<int>())];
        foreach (ErrorProfile profile in profiles)
            foreach (ErrorProfileEntry entry in profile.Entries) own[entry.Class.Id].Add(profile.Test);
        Dictionary<string, int> byKey = new(StringComparer.Ordinal);
        Dictionary<string, List<(int Class, bool Located)>> byText = new(StringComparer.Ordinal);
        foreach (ErrorClass error in classes)
            foreach (ErrorSignature form in error.Forms)
            {
                if (!form.IsLocatable || form.IsLocated) byKey.TryAdd(form.Key, error.Id);
                if (!form.IsLocatable) continue;
                if (!byText.TryGetValue(form.FramelessKey, out List<(int Class, bool Located)>? found)) byText[form.FramelessKey] = found = [];
                found.Add((error.Id, form.IsLocated));
            }

        // Each start of an earlier build read once per frame, and matched to this build's errors.
        HashSet<int>?[][] present = [.. classes.Select(_ => new HashSet<int>?[current])];
        List<Reading> unmatched = [];
        for (int build = 0; build < current; build++)
        {
            if (!builds[build].IsAvailable) continue;
            for (int test = 0; test < tests.Length; test++)
            {
                if (tests[test].Entry(builds[build].BuildId) is not { } entry) continue;
                foreach (Reading reading in Readings(entry, test, build, read))
                {
                    bool matched = false;
                    foreach (int error in Matches(reading, byKey, byText, own))
                    {
                        (present[error][build] ??= []).Add(test);
                        matched = true;
                    }
                    if (!matched) unmatched.Add(reading);
                }
            }
        }

        ErrorTrend[] trends = new ErrorTrend[classes.Count];
        foreach (ErrorClass error in classes)
        {
            List<ErrorTrendBuild> trend = [];
            for (int build = 0; build < current; build++)
                trend.Add(Presence(builds[build], present[error.Id][build], own[error.Id], tests, error.Forms.Any(static form => form.IsLocatable)));
            trend.Add(new ErrorTrendBuild(builds[current].BuildId, builds[current].BuildNumber, true, AdoErrorPresence.Present, own[error.Id].Count));
            trends[error.Id] = new ErrorTrend { Status = Status(trend), Builds = trend };
        }

        // The errors of earlier builds: a text that only a frame tells apart, listed somewhere without
        // its frame, is one error by its text.
        HashSet<string> textOnly = new(unmatched.Where(static reading => reading.Form.IsLocatable && !reading.HasFrame)
            .Select(static reading => reading.Form.FramelessKey), StringComparer.Ordinal);
        List<(EarlierError Error, int Last)> earlier = [];
        foreach (IGrouping<string, Reading> group in unmatched.GroupBy(reading => reading.Form.IsLocatable && textOnly.Contains(reading.Form.FramelessKey)
            ? "t" + reading.Form.FramelessKey : "k" + reading.Form.Key, StringComparer.Ordinal))
        {
            bool byTextOnly = group.Key[0] == 't';
            HashSet<int> testsOf = [.. group.Select(static reading => reading.Test)];
            HashSet<int> listedWhole = [.. group.Where(static reading => ErrorClassifier.StartIsWhole(reading.Start)).Select(static reading => reading.Test)];
            if (!AbsentNow(testsOf, listedWhole, group.First().Form, byTextOnly, reported, failures, profiles, tests)) continue;
            List<ErrorTrendBuild> trend = [];
            for (int build = 0; build < current; build++)
            {
                HashSet<int> had = [.. group.Where(reading => reading.Build == build).Select(static reading => reading.Test)];
                trend.Add(Presence(builds[build], had.Count > 0 ? had : null, testsOf, tests, group.First().Form.IsLocatable));
            }
            trend.Add(new ErrorTrendBuild(builds[current].BuildId, builds[current].BuildNumber, true, AdoErrorPresence.Absent, 0));
            // Its latest listed start shows it.
            Reading latest = group.OrderByDescending(static reading => reading.Build).ThenBy(static reading => reading.Test).First();
            EarlierError item = new()
            {
                Form = latest.Form, Start = latest.Start, Trend = new ErrorTrend { Status = Status(trend), Builds = trend },
                Tests = [.. testsOf.Select(test => (tests[test].Name, tests[test].Storage)).OrderBy(static test => test.Name, StringComparer.Ordinal)
                    .ThenBy(static test => test.Storage ?? "", StringComparer.OrdinalIgnoreCase)],
                ListedByText = byTextOnly,
                KnownIssues = binder.Bind([latest.Form.Id], [(latest.Start, ErrorClassifier.StartIsWhole(latest.Start))]),
            };
            earlier.Add((item, group.Max(static reading => reading.Build)));
        }
        // The most recently seen first, then the most tests, then by signature.
        return (trends, [.. earlier.OrderByDescending(static item => item.Last).ThenByDescending(static item => item.Error.Tests.Count)
            .ThenBy(static item => item.Error.Signature, StringComparer.Ordinal).Select(static item => item.Error)]);
    }

    // The forms of one test's starts in one earlier build: one per listed frame when the form holds
    // the test's own frame, otherwise one.
    private static IEnumerable<Reading> Readings(AdoTestHistoryEntry entry, int test, int build, Func<IReadOnlyList<string>, string?, bool, ErrorSignature> read)
    {
        for (int index = 0; index < entry.ErrorMessages.Count; index++)
        {
            string start = entry.ErrorMessages[index];
            IReadOnlyList<string> scanned = ErrorText.ScannedLines(start);
            if (scanned.Count == 0) continue;
            bool whole = ErrorClassifier.StartIsWhole(start);
            ErrorSignature form = read(scanned, null, whole);
            IReadOnlyList<string> frames = index < entry.ErrorMessageFrames.Count ? entry.ErrorMessageFrames[index] : [];
            if (!form.IsLocatable || frames.Count == 0) { yield return new Reading(test, build, form, false, start); continue; }
            foreach (string frame in frames) yield return new Reading(test, build, read(scanned, frame, whole), true, start);
        }
    }

    // This build's errors that a reading is: by its key when the frame is either not part of the form
    // or on both sides, by its text and one of the error's own tests when a side has no frame.
    private static IEnumerable<int> Matches(Reading reading, Dictionary<string, int> byKey, Dictionary<string, List<(int Class, bool Located)>> byText,
        HashSet<int>[] own)
    {
        ErrorSignature form = reading.Form;
        if (!form.IsLocatable || reading.HasFrame)
            if (byKey.TryGetValue(form.Key, out int error)) yield return error;
        if (!form.IsLocatable || !byText.TryGetValue(form.FramelessKey, out List<(int Class, bool Located)>? texts)) yield break;
        foreach ((int Class, bool Located) text in texts)
            if ((!reading.HasFrame || !text.Located) && own[text.Class].Contains(reading.Test)) yield return text.Class;
    }

    // Whether an error was in an earlier build: present with the tests that had it there, else absent
    // when one of its tests ran there and every one that failed listed its messages whole, and their
    // frames too when the test's own frame tells the error apart.
    private static ErrorTrendBuild Presence(AdoBuildTestSummary build, HashSet<int>? had, IEnumerable<int> testsOf, Test[] tests, bool located)
    {
        if (!build.IsAvailable) return new ErrorTrendBuild(build.BuildId, build.BuildNumber, false, AdoErrorPresence.Unknown, 0);
        if (had is { Count: > 0 }) return new ErrorTrendBuild(build.BuildId, build.BuildNumber, false, AdoErrorPresence.Present, had.Count);
        bool ran = false;
        foreach (int test in testsOf)
        {
            AdoTestHistoryEntry? entry = tests[test].Entry(build.BuildId);
            switch (entry?.Outcome)
            {
                case AdoTestHistoryOutcome.Passed:
                    ran = true;
                    break;
                case AdoTestHistoryOutcome.Failed or AdoTestHistoryOutcome.Flaky:
                    if (!ListedWhole(entry, located)) return new ErrorTrendBuild(build.BuildId, build.BuildNumber, false, AdoErrorPresence.Unknown, 0);
                    ran = true;
                    break;
            }
        }
        return new ErrorTrendBuild(build.BuildId, build.BuildNumber, false, ran ? AdoErrorPresence.Absent : AdoErrorPresence.Unknown, 0);
    }

    // Every error of a test that failed in a build was listed whole: no start cut or dropped, none of
    // its results without a message, no rerun inside its task, and for an error that the test's own
    // frame tells apart, no frame dropped.
    private static bool ListedWhole(AdoTestHistoryEntry entry, bool located) => !entry.ErrorMessagesDropped && !entry.ErrorsIncomplete
        && !(located && entry.ErrorMessageFramesDropped) && entry.ErrorMessages.Count > 0 && entry.ErrorMessages.All(ErrorClassifier.StartIsWhole);

    // Whether an error of earlier builds is known to be absent from this build: at least one of its
    // tests ran in it, and each one that did passed, or is reported with every failed attempt read and
    // without that error, which a whole start of it gave. A start cut or of many lines reads as
    // another text than this build's whole message, so it says nothing of whether the test still has
    // it. A test that failed without being reported, past the failure limit, leaves it unknown.
    private static bool AbsentNow(HashSet<int> testsOf, HashSet<int> listedWhole, ErrorSignature form, bool byTextOnly, int reported,
        IReadOnlyList<AdoTestFailure> failures, IReadOnlyList<ErrorProfile> profiles, Test[] tests)
    {
        bool ran = false;
        foreach (int test in testsOf)
        {
            if (test < reported)
            {
                if (!listedWhole.Contains(test)) return false;
                if (failures[test].Attempts.Any(static attempt => attempt.OutcomeClass == AdoTestOutcomeClass.Failure && ErrorText.ScannedLines(attempt.ErrorMessage).Count == 0))
                    return false;
                if (profiles[test].Entries.SelectMany(static entry => entry.Class.Forms).Any(now => byTextOnly
                    ? now.IsLocatable && now.FramelessKey == form.FramelessKey : now.Key == form.Key))
                    return false;
                ran = true;
                continue;
            }
            switch (tests[test].Now?.Outcome)
            {
                case AdoTestHistoryOutcome.Passed:
                    ran = true;
                    break;
                case AdoTestHistoryOutcome.Failed or AdoTestHistoryOutcome.Flaky:
                    return false;
            }
        }
        return ran;
    }

    // The status from the known builds, the current one last.
    private static AdoErrorTrend Status(List<ErrorTrendBuild> builds)
    {
        bool now = builds[^1].Presence == AdoErrorPresence.Present;
        bool[] known = [.. builds.Take(builds.Count - 1).Where(static build => build.Presence != AdoErrorPresence.Unknown)
            .Select(static build => build.Presence == AdoErrorPresence.Present)];
        if (known.Length == 0) return AdoErrorTrend.Unknown;
        int runs = 0;
        bool previous = false;
        foreach (bool present in known.Append(now))
        {
            if (present && !previous) runs++;
            previous = present;
        }
        if (now) return !known.Contains(true) ? AdoErrorTrend.New : runs == 1 ? AdoErrorTrend.StillFailing : AdoErrorTrend.Flaky;
        return runs == 1 ? AdoErrorTrend.Fixed : AdoErrorTrend.Flaky;
    }

    private sealed record Reading(int Test, int Build, ErrorSignature Form, bool HasFrame, string Start);

    private sealed class Test(string name, string? storage, IReadOnlyList<AdoTestHistoryEntry> history)
    {
        private readonly Dictionary<int, AdoTestHistoryEntry> byBuild = history.GroupBy(static entry => entry.BuildId)
            .ToDictionary(static group => group.Key, static group => group.First());

        internal string Name { get; } = name;
        internal string? Storage { get; } = storage;
        // The test's cell in this build.
        internal AdoTestHistoryEntry? Now { get; } = history.LastOrDefault(static entry => entry.IsCurrent);

        internal AdoTestHistoryEntry? Entry(int buildId) => byBuild.GetValueOrDefault(buildId);
    }
}
