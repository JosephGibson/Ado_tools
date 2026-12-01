using System.Text.Json;
using AdoToolkit.Core.Http;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.Reporting.Highlighting;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.TestRuns;

// What history keeps of a failed result's error message: the start that the classifier reads,
// as the listing sent it, and for each test at most five distinct starts of a build.
[Trait("Culture", "Invariant")]
public sealed class HistoryErrorsTests
{
    [Fact]
    public void TheStartIsTheFirstTwentyLinesAsSent()
    {
        string lines = string.Join("\r\n", Enumerable.Range(1, 25).Select(static line => "Line " + line.ToString(CultureInfo.InvariantCulture)));
        Assert.Equal(string.Join("\r\n", Enumerable.Range(1, 20).Select(static line => "Line " + line.ToString(CultureInfo.InvariantCulture))),
            ErrorMessageStart.Of(lines));
        // Blank lines count, as the classifier reads them; a short message is kept whole.
        Assert.Equal("Assert failed:\n\nExpected: 1\r\n", ErrorMessageStart.Of("Assert failed:\n\nExpected: 1\r\n"));
        Assert.Null(ErrorMessageStart.Of(null));
        Assert.Null(ErrorMessageStart.Of(""));
    }

    // A start never holds more than MaximumCharacters, and a cut never splits a surrogate pair.
    [Fact]
    public void ALongLineIsCutWithoutSplittingAPair()
    {
        string line = new string('x', ErrorMessageStart.MaximumCharacters - 1) + "😀 and more";
        string start = ErrorMessageStart.Of(line)!;
        Assert.Equal(ErrorMessageStart.MaximumCharacters - 1, start.Length);
        Assert.Equal(new string('x', ErrorMessageStart.MaximumCharacters - 1), start);
    }

    // The distinct starts of a test's failed records, five at most in record order, each with the
    // pipeline key of its first record, and whether some were dropped; a passed record's message is
    // not kept.
    [Fact]
    public void ABuildKeepsFiveDistinctStartsPerTest()
    {
        static TestResultRecord Record(int id, string outcome, string? message, string key) => new()
        { RunId = 1, ResultId = id, RunOrder = 1, PipelineKey = key, Outcome = outcome, ErrorMessage = message };
        TestIdentity identity = TestIdentity.ForAutomated("Synthetic.dll", "Synthetic.Tests.Totals");
        TestIdentityGroup many = new()
        {
            Identity = identity,
            Records = [.. Enumerable.Range(1, 7).Select(static id => Record(id, "Failed", "Error " + "ABCDEFG"[id - 1], id % 2 == 0 ? "Tests_FR" : "Tests_EN")),
                Record(8, "Failed", "Error A", "Tests_EN"), Record(9, "Passed", "Passed with a warning", "Tests_EN")],
        };
        TestIdentity quiet = TestIdentity.ForAutomated("Synthetic.dll", "Synthetic.Tests.Quiet");
        TestIdentityGroup silent = new() { Identity = quiet, Records = [Record(10, "Failed", null, "Tests_EN")] };
        HistoryBuildData data = HistoryBuildData.FromGroups([many, silent], TestContext.Current.CancellationToken);
        HistoryErrors errors = data.Errors[identity];
        Assert.Equal(["Error A", "Error B", "Error C", "Error D", "Error E"], errors.Starts);
        Assert.True(errors.Dropped);
        Assert.Equal(["Tests_EN", "Tests_FR", "Tests_EN", "Tests_FR", "Tests_EN"], errors.Keys);
        Assert.False(data.Errors.ContainsKey(quiet));
    }

    // Each start keeps the distinct frames of the test's own code that its results listed, five at
    // most: one message thrown at two places keeps both places, and a sixth frame marks the frames
    // dropped, as a sixth start marks the starts.
    [Fact]
    public void AStartKeepsEachDistinctFrameOfItsResults()
    {
        static TestResultRecord Record(int id, string message, string? frame) => new()
        { RunId = 1, ResultId = id, RunOrder = 1, PipelineKey = "Tests_EN", Outcome = "Failed", ErrorMessage = message, Frame = frame };
        TestIdentity identity = TestIdentity.ForAutomated("Synthetic.dll", "Synthetic.Tests.Totals");
        TestIdentityGroup two = new()
        {
            Identity = identity,
            Records = [Record(1, "Cart is empty", "Synthetic.Pages.CartPage.Open"), Record(2, "Cart is empty", "Synthetic.Pages.CartPage.Add"),
                Record(3, "Cart is empty", "Synthetic.Pages.CartPage.Open"), Record(4, "Cart is gone", null)],
        };
        HistoryErrors errors = HistoryBuildData.FromGroups([two], TestContext.Current.CancellationToken).Errors[identity];
        Assert.Equal(["Cart is empty", "Cart is gone"], errors.Starts);
        Assert.Equal(["Synthetic.Pages.CartPage.Open", "Synthetic.Pages.CartPage.Add"], errors.Frames[0]);
        Assert.Empty(errors.Frames[1]);
        Assert.False(errors.Dropped);

        TestIdentityGroup six = new()
        {
            Identity = identity,
            Records = [.. Enumerable.Range(1, 6).Select(static id => Record(id, "Cart is empty", "Synthetic.Pages.Page" + id.ToString(CultureInfo.InvariantCulture) + ".Open"))],
        };
        HistoryErrors many = HistoryBuildData.FromGroups([six], TestContext.Current.CancellationToken).Errors[identity];
        Assert.Equal(HistoryErrors.MaximumFrames, Assert.Single(many.Frames).Count);
        Assert.Equal((false, true), (many.Dropped, many.FramesDropped));
        Assert.False(errors.FramesDropped);
    }

    // A test rerun inside its task keeps its attempts in sub-results, which a listing does not carry,
    // and a failed result without a message says nothing of its error: either leaves the test's errors
    // in that build incomplete. A test that failed with its messages, or passed, is complete.
    [Fact]
    public void ARerunOrAResultWithoutAMessageLeavesTheTestsErrorsIncomplete()
    {
        static TestIdentityGroup Group(string name, params TestResultRecord[] records) =>
            new() { Identity = TestIdentity.ForAutomated("Synthetic.dll", "Synthetic.Tests." + name), Records = records };
        static TestResultRecord Record(int id, string outcome, string? message, string? groupType = null) => new()
        { RunId = 1, ResultId = id, RunOrder = 1, PipelineKey = "Tests_EN", Outcome = outcome, ErrorMessage = message, ResultGroupType = groupType };
        TestIdentityGroup rerun = Group("Rerun", Record(1, "Passed", null, "rerun"));
        TestIdentityGroup silent = Group("Silent", Record(2, "Failed", "Cart is empty"), Record(3, "Failed", null));
        TestIdentityGroup failed = Group("Failed", Record(4, "Failed", "Cart is empty"));
        TestIdentityGroup passed = Group("Passed", Record(5, "Passed", null));
        // A message of white space only says nothing either.
        TestIdentityGroup blank = Group("Blank", Record(6, "Failed", " \r\n"));
        HistoryBuildData data = HistoryBuildData.FromGroups([rerun, silent, failed, passed, blank], TestContext.Current.CancellationToken);
        Assert.True(data.Incomplete.SetEquals([rerun.Identity, silent.Identity, blank.Identity]));
    }

    // A failed result's listed trace gives its record the first frame of the test's own code, as an
    // error's key holds it; a passed result, no trace, or no such frame gives none.
    [Fact]
    public void ARecordKeepsTheOwnFrameOfAFailedResultsListedTrace()
    {
        AdoTestRun run = new()
        {
            Id = 201, Name = "UI tests", BuildId = 401, State = "Completed", TeamProject = "Synthetic Web", CollectionUri = new Uri("https://ado.example.test/Collection/"),
        };
        PipelineGrouping grouping = PipelineGrouping.Create([run]);
        const string Trace = "   at Vendor.Driver.Click()\r\n   at Synthetic.Pages.CartPage.<AddAsync>d__4.MoveNext() in C:\\agent\\_work\\1\\s\\CartPage.cs:line 9";
        TestResultRecord Record(string outcome, string? trace) => TestFailureRetrievalService.ToRecord(new TestResultListingDto
        {
            Id = 1, Outcome = outcome, AutomatedTestName = "Synthetic.Tests.CartTests.Add", ErrorMessage = "Cart is empty", StackTrace = trace,
        }, run, 1, grouping);
        Assert.Equal("Synthetic.Pages.CartPage.AddAsync", Record("Failed", Trace).Frame);
        Assert.Null(Record("Passed", Trace).Frame);
        Assert.Null(Record("Failed", null).Frame);
        Assert.Null(Record("Failed", "   at Vendor.Driver.Click()").Frame);
    }

    // A listing keeps only the lines of a trace that its frame is read from, so a large outage does
    // not hold every trace whole until its records are made.
    [Fact]
    public void AListingKeepsTheLinesOfATraceThatItsFrameIsReadFrom()
    {
        string[] lines = [.. Enumerable.Range(1, 200).Select(static line => "   at Vendor.Driver.Step" + line.ToString(CultureInfo.InvariantCulture) + "()")];
        lines[StackTraceLexer.MaximumFrameLines - 1] = "   at Synthetic.Pages.CartPage.Add() in C:\\agent\\_work\\1\\s\\CartPage.cs:line 9";
        string json = "{\"count\":1,\"value\":[{\"id\":1,\"outcome\":\"Failed\",\"automatedTestName\":\"Synthetic.Tests.CartTests.Add\",\"stackTrace\":"
            + JsonSerializer.Serialize(string.Join("\r\n", lines)) + "}]}";
        TestResultListingDto listed = Assert.Single(JsonSerializer.Deserialize(json, AdoJsonContext.Default.TestResultListingPageDto)!.Value!);
        Assert.Equal(string.Join("\r\n", lines.Take(StackTraceLexer.MaximumFrameLines)), listed.StackTrace);
        Assert.Equal("Synthetic.Pages.CartPage.Add", ErrorText.KeyFrameOf(listed.AutomatedTestName, listed.StackTrace));
        // A trace without a line break is kept to a bound.
        TestResultListingDto wide = Assert.Single(JsonSerializer.Deserialize("{\"count\":1,\"value\":[{\"id\":1,\"stackTrace\":\"" + new string('x', 300_000) + "\"}]}",
            AdoJsonContext.Default.TestResultListingPageDto)!.Value!);
        Assert.Equal(TraceHeadConverter.MaximumCharacters, wide.StackTrace!.Length);
    }

    // A build keeps at most MaximumCharacters of distinct starts, so a large outage stays small in
    // memory: the tests read after that keep none, and a test that lost some says so. Identical
    // starts of several tests share one string and count once.
    [Fact]
    public void ABuildKeepsABoundedAmountOfText()
    {
        static TestIdentityGroup Group(int test, params string[] messages) => new()
        {
            Identity = TestIdentity.ForAutomated("Synthetic.dll", "Synthetic.Tests.T" + test.ToString(CultureInfo.InvariantCulture)),
            Records = [.. messages.Select((message, index) => new TestResultRecord
                { RunId = 1, ResultId = 10 * test + index, RunOrder = 1, Outcome = "Failed", ErrorMessage = message })],
        };
        static string Start(int test) => new string('x', ErrorMessageStart.MaximumCharacters - 6) + test.ToString("D6", CultureInfo.InvariantCulture);
        int fit = HistoryErrors.MaximumCharacters / ErrorMessageStart.MaximumCharacters;
        TestIdentityGroup[] groups = [.. Enumerable.Range(0, fit - 1).Select(test => Group(test, Start(test))),
            Group(fit - 1, Start(fit - 1), Start(1_000_000)), .. Enumerable.Range(fit, 5).Select(test => Group(test, Start(test)))];
        HistoryBuildData data = HistoryBuildData.FromGroups(groups, TestContext.Current.CancellationToken);
        Assert.Equal(fit, data.Errors.Count);
        Assert.True(data.Errors[groups[fit - 1].Identity].Dropped);
        Assert.False(data.Errors[groups[0].Identity].Dropped);
        Assert.False(data.Errors.ContainsKey(groups[^1].Identity));

        // Two strings of one text, as two listed results would bring them.
        HistoryBuildData shared = HistoryBuildData.FromGroups([Group(1, new string("Cart is empty".AsSpan())), Group(2, new string("Cart is empty".AsSpan()))],
            TestContext.Current.CancellationToken);
        Assert.Same(shared.Errors[groups[1].Identity].Starts[0], shared.Errors[groups[2].Identity].Starts[0]);
    }
}
