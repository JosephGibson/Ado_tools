using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Reporting.Errors;

// An error over the builds of the history: present where a listed start reads as one of its forms,
// absent where its tests ran without it and every message of theirs was listed whole, unknown
// otherwise, and a status from the known builds only. Builds 396 to 400 are the earlier builds, 401
// the current one.
public sealed class ErrorTrendTests
{
    private static readonly Uri Collection = new("https://ado.example.test/Collection/");
    private static readonly PipelineGrouping Grouping = PipelineGrouping.Create([Run(301)]);
    private const string Error = "Cart is empty";
    private const string Other = "Price was 0";

    // One code per earlier build: P the error, O another error, A passed, N not run, U a build that
    // could not be read; C another error cut at the listing's limit, D another error with starts
    // dropped, R a rerun inside its task.
    [Theory]
    [InlineData("AAAAA", AdoErrorTrend.New)]
    [InlineData("OOOOO", AdoErrorTrend.New)]
    [InlineData("CCCCA", AdoErrorTrend.New)]
    [InlineData("PPPPP", AdoErrorTrend.StillFailing)]
    [InlineData("AAPPP", AdoErrorTrend.StillFailing)]
    [InlineData("PUNPP", AdoErrorTrend.StillFailing)]
    [InlineData("PPAPP", AdoErrorTrend.Flaky)]
    [InlineData("PAAAA", AdoErrorTrend.Flaky)]
    [InlineData("UUUUU", AdoErrorTrend.Unknown)]
    [InlineData("NNNNN", AdoErrorTrend.Unknown)]
    [InlineData("CDRCD", AdoErrorTrend.Unknown)]
    public void EachStatusFollowsTheKnownBuilds(string codes, AdoErrorTrend status)
    {
        ErrorClassification errors = Classify([Failure("Totals", Error, codes)], [], codes);
        Assert.Equal(status, Trend(errors, Error).Status);
    }

    // Each build names whether the error was there and how many tests had it, so that an error that
    // is always there still shows whether it grows; the first and last builds follow.
    [Fact]
    public void EachBuildCountsTheTestsThatHadTheError()
    {
        ErrorClassification errors = Classify([Failure("Totals", Error, "AUPPN"), Failure("Rounding", Error, "NNAPP", ordinal: 2)], [], "AUPPN");
        ErrorTrend trend = Trend(errors, Error);
        Assert.Equal([AdoErrorPresence.Absent, AdoErrorPresence.Unknown, AdoErrorPresence.Present, AdoErrorPresence.Present, AdoErrorPresence.Present, AdoErrorPresence.Present],
            trend.Builds.Select(static build => build.Presence));
        Assert.Equal([0, 0, 1, 2, 1, 2], trend.Builds.Select(static build => build.Tests));
        Assert.Equal((398, 401), (trend.FirstSeen!.BuildId, trend.LastSeen!.BuildId));
        Assert.Equal(AdoErrorTrend.StillFailing, trend.Status);
        Assert.True(trend.Builds[^1].IsCurrent);
    }

    // A start that reads as the error is a match, even cut at the listing's limit after its first line.
    [Fact]
    public void AMatchNeedsNoCertaintyAboutTheRest()
    {
        AdoTestFailure failure = Failure("Totals", Error, "AAAAA");
        failure = WithEarlier(failure, 400, Entry(400, AdoTestHistoryOutcome.Failed, Error + "\r\n" + new string('x', ErrorMessageStart.ListingCut)));
        Assert.Equal(AdoErrorTrend.StillFailing, Trend(Classify([failure], [], "AAAAA"), Error).Status);
    }

    // The errors of earlier builds that this build is known to be without, the most recently seen
    // first: Price was 0 of a test that now fails with another error, Rounded of a test that passes
    // now, and Coupon refused, which came and went. Discount missing is not listed: its test failed
    // in this build past the failure limit, so the error may still be there.
    [Fact]
    public void AnErrorOfEarlierBuildsIsListedOnlyWhenThisBuildIsKnownToBeWithoutIt()
    {
        HistoryTest[] earlier =
        [
            History("Rounding", AdoTestHistoryOutcome.Passed, "NNPPA", "Rounded to 19,99"),
            History("Coupon", AdoTestHistoryOutcome.Passed, "PAPAA", "Coupon refused"),
            History("Discount", AdoTestHistoryOutcome.Failed, "AAAAP", "Discount missing"),
        ];
        ErrorClassification errors = Classify([Failure("Totals", Error, "AAAOO")], earlier, "AAAAA");
        Assert.Equal(["Price was 0", "Rounded to 19,99", "Coupon refused"], errors.EarlierErrors.Select(static error => error.Start));
        Assert.Equal([AdoErrorTrend.Fixed, AdoErrorTrend.Fixed, AdoErrorTrend.Flaky], errors.EarlierErrors.Select(static error => error.Trend.Status));
        Assert.Equal([(399, 400), (398, 399), (396, 398)], errors.EarlierErrors.Select(static error => (error.Trend.FirstSeen!.BuildId, error.Trend.LastSeen!.BuildId)));
        Assert.Equal(["Synthetic.Orders.OrderTests.Totals"], errors.EarlierErrors[0].Tests.Select(static test => test.Name));
        Assert.All(errors.EarlierErrors, static error =>
        {
            Assert.Equal(AdoErrorPresence.Absent, error.Trend.Builds[^1].Presence);
            Assert.False(error.ListedByText);
            Assert.Equal(ErrorSignatureId.Of(error.Form.Key), error.Signature);
        });
        Assert.Equal(AdoErrorTrend.New, Trend(errors, Error).Status);
    }

    // A test that recurs just past the failure limit is not reported, so its error has no group in
    // this build: the error is not fixed, and it is not listed. Once the test passes, it is.
    [Fact]
    public void AFailurePastTheLimitDoesNotMakeAnErrorFixed()
    {
        Assert.Empty(Classify([Failure("Totals", Error, "AAAAA")], [History("Rounding", AdoTestHistoryOutcome.Failed, "PPPPP", "Rounded to 19,99")], "AAAAA").EarlierErrors);
        Assert.Empty(Classify([Failure("Totals", Error, "AAAAA")], [History("Rounding", AdoTestHistoryOutcome.Flaky, "PPPPP", "Rounded to 19,99")], "AAAAA").EarlierErrors);
        Assert.Equal(AdoErrorTrend.Fixed, Assert.Single(Classify([Failure("Totals", Error, "AAAAA")],
            [History("Rounding", AdoTestHistoryOutcome.Passed, "PPPPP", "Rounded to 19,99")], "AAAAA").EarlierErrors).Trend.Status);
        // A reported test with a failed attempt that has no message may still have it.
        AdoTestFailure silent = Failure("Totals", Error, "OOOOO");
        silent = new AdoTestFailure
        {
            Ordinal = 1, ShortName = silent.ShortName, TestName = silent.TestName, CollectionUri = Collection, History = silent.History,
            Attempts = [.. silent.Attempts, Attempt(2, null)],
        };
        Assert.Empty(Classify([silent], [], "OOOOO").EarlierErrors);
    }

    // A start that the listing cut reads as another text than this build's whole message: it is no
    // evidence that this build is without an error, so nothing is listed as fixed, and the builds that
    // cut it say nothing of the error's trend.
    [Fact]
    public void ACutStartIsNoEvidenceThatThisBuildIsWithoutTheError()
    {
        string message = "Synthetic.Shop.ApiException: Request failed: " + new string('x', 9_000);
        AdoTestHistoryEntry Cut(int build) => Entry(build, AdoTestHistoryOutcome.Failed, message[..ErrorMessageStart.ListingCut]);
        ErrorClassification errors = Classify([WithEarlier(WithEarlier(Failure("Catalog", message, "AAAAA"), 399, Cut(399)), 400, Cut(400))], [], "AAAAA");
        Assert.Empty(errors.EarlierErrors);
        ErrorTrend trend = Assert.Single(errors.Trends);
        Assert.Equal([AdoErrorPresence.Absent, AdoErrorPresence.Absent, AdoErrorPresence.Absent, AdoErrorPresence.Unknown, AdoErrorPresence.Unknown, AdoErrorPresence.Present],
            trend.Builds.Select(static build => build.Presence));
        // A test that passes now is without it, whatever its earlier starts were.
        HistoryTest passes = History("Catalog", AdoTestHistoryOutcome.Passed, "AAAAA", null, Cut(399), Cut(400));
        Assert.Equal(AdoErrorTrend.Fixed, Assert.Single(Classify([Failure("Totals", Error, "AAAAA")], [passes], "AAAAA").EarlierErrors).Trend.Status);
    }

    // A default message keys on the test's own frame. With the frames listed, a start is the error at
    // the same frame, whichever test had it; without them, only the error's own tests count, since
    // one text at two places is two errors, and an earlier error of another test is listed by text.
    [Fact]
    public void ALocatedErrorMatchesByItsFrameOrByItsOwnTestsText()
    {
        const string Sequence = "System.InvalidOperationException: Sequence contains no elements";
        AdoTestFailure Open(params AdoTestHistoryEntry[] earlier) => new()
        {
            Ordinal = 1, ShortName = "Open", TestName = "Synthetic.Web.Tests.CartTests.Open", CollectionUri = Collection,
            Attempts = [Attempt(1, Sequence, "   at System.Linq.ThrowHelper.ThrowNoElementsException()\r\n" + Frame("Synthetic.Web.Pages.CartPage.Open"))],
            History = [.. earlier, Current()],
        };
        static AdoTestHistoryEntry Located(params string[] frames) => new()
        {
            BuildId = 400, BuildNumber = BuildNumber(400), Outcome = AdoTestHistoryOutcome.Failed, WebUrl = Url(400), ErrorMessages = [Sequence],
            ErrorMessageKeys = [Grouping.KeyOf(301)], ErrorMessageFrames = [frames],
        };
        AdoTestHistoryEntry passed = Entry(400, AdoTestHistoryOutcome.Passed, null);

        // The same frame, of the test itself or of another one.
        Assert.Equal(AdoErrorTrend.StillFailing, Trend(Classify([Open(Located("Synthetic.Web.Pages.CartPage.Open"))], [], "AAAAA"), Sequence).Status);
        ErrorClassification other = Classify([Open(passed)], [History("Checkout", AdoTestHistoryOutcome.Passed, "AAAAA", null, Located("Synthetic.Web.Pages.CartPage.Open"))], "AAAAA");
        Assert.Equal(AdoErrorTrend.StillFailing, Trend(other, Sequence).Status);
        Assert.Empty(other.EarlierErrors);
        // Another frame is another error, which this build is without.
        ErrorClassification moved = Classify([Open(Located("Synthetic.Web.Pages.CartPage.Close"))], [], "AAAAA");
        Assert.Equal(AdoErrorTrend.New, Trend(moved, Sequence).Status);
        EarlierError close = Assert.Single(moved.EarlierErrors);
        Assert.Equal((AdoErrorTrend.Fixed, false), (close.Trend.Status, close.ListedByText));
        Assert.EndsWith("|@Synthetic.Web.Pages.CartPage.Close", close.Form.Key, StringComparison.Ordinal);
        // Without frames, the test's own text is the error; another test's is an error by its text.
        Assert.Equal(AdoErrorTrend.StillFailing, Trend(Classify([Open(Located())], [], "AAAAA"), Sequence).Status);
        ErrorClassification text = Classify([Open(passed)], [History("Checkout", AdoTestHistoryOutcome.Passed, "AAAAA", null, Located())], "AAAAA");
        Assert.Equal(AdoErrorTrend.New, Trend(text, Sequence).Status);
        EarlierError byText = Assert.Single(text.EarlierErrors);
        Assert.Equal((AdoErrorTrend.Fixed, true), (byText.Trend.Status, byText.ListedByText));
        Assert.Equal("Synthetic.Web.Tests.Checkout", Assert.Single(byText.Tests).Name);
    }

    // A dropped frame might have been the error's: it leaves unknown the presence of an error that a
    // frame tells apart, and says nothing of one that it does not.
    [Fact]
    public void ADroppedFrameMattersOnlyToALocatedError()
    {
        const string Sequence = "System.InvalidOperationException: Sequence contains no elements";
        AdoTestFailure Test(string message) => WithEarlier(Failure("Totals", message, "AAAAA"), 400, Entry(400, AdoTestHistoryOutcome.Failed, Other, framesDropped: true));
        Assert.Equal(AdoErrorTrend.New, Trend(Classify([Test(Error)], [], "AAAAA"), Error).Status);
        Assert.Equal(AdoErrorTrend.New, Trend(Classify([WithEarlier(Failure("Totals", Sequence, "AAAAA"), 400, Entry(400, AdoTestHistoryOutcome.Failed, Other))], [], "AAAAA"), Sequence).Status);
        Assert.Equal(AdoErrorTrend.StillFailing, Trend(Classify([WithEarlier(Test(Sequence), 399, Entry(399, AdoTestHistoryOutcome.Failed, Sequence))], [], "AAAAA"), Sequence).Status);
        // Builds 396 to 399 passed, so only 400 is in question.
        ErrorTrend trend = Trend(Classify([Test(Sequence)], [], "AAAAA"), Sequence);
        Assert.Equal(AdoErrorPresence.Unknown, trend.Builds[4].Presence);
        Assert.Equal(AdoErrorTrend.New, trend.Status);
    }

    // Without a window there is nothing to compare: every error's trend is unknown.
    [Fact]
    public void WithoutAHistoryEveryTrendIsUnknown()
    {
        ErrorClassification errors = ErrorClassifier.Classify([Failure("Totals", Error, "")], Grouping, BuiltInErrorRules.All);
        ErrorTrend trend = Assert.Single(errors.Trends);
        Assert.Equal(AdoErrorTrend.Unknown, trend.Status);
        Assert.Empty(trend.Builds);
        Assert.Empty(errors.EarlierErrors);
    }

    private static ErrorTrend Trend(ErrorClassification errors, string line) =>
        errors.Trends[Assert.Single(errors.Classes, error => error.Forms.Any(form => form.Line == line)).Id];

    private static ErrorClassification Classify(IReadOnlyList<AdoTestFailure> failures, IReadOnlyList<HistoryTest> earlier, string codes) =>
        ErrorClassifier.Classify(failures, Grouping, BuiltInErrorRules.All, null, new ErrorTriageInput { Builds = Window(codes), HistoryTests = earlier });

    // Builds 396 to 401, the current one last; a build coded U could not be read.
    private static AdoBuildTestSummary[] Window(string codes) => [.. Enumerable.Range(396, 6).Select(id => new AdoBuildTestSummary
    {
        BuildId = id, BuildNumber = BuildNumber(id), IsCurrent = id == 401, IsAvailable = id == 401 || codes.Length < id - 395 || codes[id - 396] != 'U',
        WebUrl = Url(id),
    })];

    // A test that fails in this build with message, and whose earlier builds follow codes.
    private static AdoTestFailure Failure(string name, string message, string codes, int ordinal = 1) => new()
    {
        Ordinal = ordinal, ShortName = name, TestName = "Synthetic.Orders.OrderTests." + name, CollectionUri = Collection,
        Attempts = [Attempt(1, message, Frame("Synthetic.Orders.OrderTests." + name))],
        History = [.. Earlier(codes, message), Current()],
    };

    // A test that does not fail in this build, with its outcome now, earlier builds that follow codes
    // with message as its error, and entries that replace those of their builds.
    private static HistoryTest History(string name, AdoTestHistoryOutcome now, string codes, string? message, params AdoTestHistoryEntry[] replaced) => new()
    {
        Name = "Synthetic.Web.Tests." + name, Storage = "Synthetic.Web.Tests.dll",
        History = [.. Earlier(codes, message ?? Other).Select(entry => replaced.FirstOrDefault(other => other.BuildId == entry.BuildId) ?? entry),
            new AdoTestHistoryEntry { BuildId = 401, BuildNumber = BuildNumber(401), Outcome = now, IsCurrent = true, WebUrl = Url(401) }],
    };

    private static AdoTestFailure WithEarlier(AdoTestFailure failure, int build, AdoTestHistoryEntry entry) => new()
    {
        Ordinal = failure.Ordinal, ShortName = failure.ShortName, TestName = failure.TestName, CollectionUri = Collection, Attempts = failure.Attempts,
        History = [.. failure.History.Select(cell => cell.BuildId == build ? entry : cell)],
    };

    private static IEnumerable<AdoTestHistoryEntry> Earlier(string codes, string message) => codes.Select((code, index) =>
    {
        int build = 396 + index;
        return code switch
        {
            'P' => Entry(build, AdoTestHistoryOutcome.Failed, message),
            'O' => Entry(build, AdoTestHistoryOutcome.Failed, Other),
            'A' => Entry(build, AdoTestHistoryOutcome.Passed, null),
            'N' => Entry(build, AdoTestHistoryOutcome.NotRun, null),
            'U' => Entry(build, AdoTestHistoryOutcome.Unavailable, null),
            'C' => Entry(build, AdoTestHistoryOutcome.Failed, Other + " " + new string('x', ErrorMessageStart.ListingCut)),
            'D' => Entry(build, AdoTestHistoryOutcome.Failed, Other, dropped: true),
            'R' => Entry(build, AdoTestHistoryOutcome.Flaky, null, incomplete: true),
            _ => throw new ArgumentOutOfRangeException(nameof(codes)),
        };
    });

    private static AdoTestHistoryEntry Entry(int build, AdoTestHistoryOutcome outcome, string? start, bool dropped = false, bool incomplete = false,
        bool framesDropped = false) => new()
    {
        BuildId = build, BuildNumber = BuildNumber(build), Outcome = outcome, WebUrl = Url(build),
        ErrorMessages = start is null ? [] : [start], ErrorMessageKeys = start is null ? [] : [Grouping.KeyOf(301)],
        ErrorMessagesDropped = dropped, ErrorsIncomplete = incomplete, ErrorMessageFramesDropped = framesDropped,
    };

    private static AdoTestHistoryEntry Current() => new() { BuildId = 401, BuildNumber = BuildNumber(401), Outcome = AdoTestHistoryOutcome.Failed, IsCurrent = true, WebUrl = Url(401) };

    private static AdoTestAttempt Attempt(int number, string? message, string? trace = null) => new()
    {
        Number = number, RunId = 301, ResultId = 10 + number, Outcome = "Failed", OutcomeClass = AdoTestOutcomeClass.Failure, ErrorMessage = message, StackTrace = trace,
    };

    private static string Frame(string method) => "   at " + method + "() in C:\\agent\\_work\\1\\s\\src\\Code.cs:line 12";

    private static string BuildNumber(int id) => "20261130." + (id - 395).ToString(CultureInfo.InvariantCulture);

    private static Uri Url(int id) => new(Collection, "_build/results?buildId=" + id.ToString(CultureInfo.InvariantCulture));

    private static AdoTestRun Run(int id) => new()
    {
        Id = id, Name = "UI tests", BuildId = 401, State = "Completed", StageName = "Tests", TeamProject = "Synthetic Web", CollectionUri = Collection,
    };
}
