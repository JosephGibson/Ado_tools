using AdoToolkit.Core.Configuration;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.Reporting.TestFailures;
using AdoToolkit.Core.Tests.Reporting.TestFailures;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Reporting.Errors;

// Which work items name an error: an entry of reporting.knownIssues by its signatures or its
// patterns, or a work item of the set by a signature in its title or its tags; and which open bugs
// track the tests whose primary error it is.
public sealed class KnownIssueMatcherTests
{
    private static readonly Uri Collection = new("https://ado.example.test/Collection/");
    private static readonly PipelineGrouping Grouping = PipelineGrouping.Create([Run(301, "Tests_EN"), Run(302, "Tests_FR")]);
    private static readonly DateTimeOffset Queued = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

    // Login refused is a known issue: the map names it, although its test has a bug of its own. Cart
    // is empty is tracked: only its test's bug names the test. Price was 0 has neither.
    [Fact]
    public void AnErrorIsKnownTrackedOrWithout()
    {
        AdoTestFailure login = Failure("Login", "Login refused", Bug(2002, "Login page"));
        AdoTestFailure cart = Failure("Cart", "Cart is empty", Bug(2001, "Cart"));
        AdoTestFailure price = Failure("Price", "Price was 0");
        ErrorClassification errors = Classify([login, cart, price], new ErrorTriageInput
        {
            KnownIssues = [Entry(4211, signatures: [Signature("Login refused")])], WorkItems = [Bug(4211, "Sign-in outage"), .. login.Bugs, .. cart.Bugs],
        });
        ErrorKnownIssue outage = Assert.Single(Known(errors, "Login refused"));
        Assert.Equal((4211, "Sign-in outage"), (outage.Id, outage.Bug!.Title));
        Assert.Equal(AdoKnownIssueStatus.Known, KnownIssueMatcher.Status(Known(errors, "Login refused"), KnownIssueMatcher.Tracked([login])));
        Assert.Equal(AdoKnownIssueStatus.Tracked, KnownIssueMatcher.Status(Known(errors, "Cart is empty"), KnownIssueMatcher.Tracked([cart])));
        Assert.Equal(AdoKnownIssueStatus.None, KnownIssueMatcher.Status(Known(errors, "Price was 0"), KnownIssueMatcher.Tracked([price])));
    }

    // Each bug that tracks some of the tests, with how many of them, in ID order: k of m.
    [Fact]
    public void TrackedCountsTheTestsOfEachBug()
    {
        AdoTestFailure first = Failure("First", "Cart is empty", Bug(2003, "Basket"), Bug(2001, "Cart"));
        AdoTestFailure second = Failure("Second", "Cart is empty", Bug(2001, "Cart"));
        AdoTestFailure third = Failure("Third", "Cart is empty");
        Assert.Equal([(2001, 2), (2003, 1)], KnownIssueMatcher.Tracked([first, second, third]).Select(static item => (item.Bug.Id, item.Tests)));
    }

    // Only an open bug tracks a test: one that could not be read is not known to be open, as for
    // HasOpenBug, and a closed one never is.
    [Fact]
    public void ABugThatIsNotKnownToBeOpenTracksNothing()
    {
        AdoTestBug unread = new() { Id = 2004, WebUrl = new Uri(Collection, "_workitems/edit/2004") };
        AdoTestBug closed = new() { Id = 2005, Title = "Basket", State = "Closed", IsOpen = false, WebUrl = new Uri(Collection, "_workitems/edit/2005") };
        AdoTestFailure test = Failure("First", "Cart is empty", unread, closed);
        Assert.False(test.HasOpenBug);
        Assert.Empty(KnownIssueMatcher.Tracked([test]));
        Assert.Equal([2001], KnownIssueMatcher.Tracked([test, Failure("Second", "Cart is empty", Bug(2001, "Cart"))]).Select(static item => item.Bug.Id));
    }

    // A signature binds a work item of the set that holds it in its title, in any case, or as one of
    // its tags; not one inside a longer word, and not another error's.
    [Fact]
    public void ASignatureInATitleOrATagNamesTheError()
    {
        string signature = Signature("Cart is empty");
        ErrorClassification errors = Classify([Failure("Cart", "Cart is empty")], new ErrorTriageInput
        {
            WorkItems =
            [
                Bug(4300, "Checkout fails [" + signature.ToUpperInvariant() + "]"), Bug(4301, "Basket", tags: ["triage", signature]),
                Bug(4302, "x" + signature + "x"), Bug(4303, "Other", tags: [Signature("Price was 0")]),
            ],
        });
        Assert.Equal([4300, 4301], Known(errors, "Cart is empty").Select(static issue => issue.Id));
        Assert.Equal([signature], KnownIssueMatcher.SignaturesIn("See " + signature.ToUpperInvariant() + "."));
    }

    // A map entry's pattern is tried where a rule's is, on each inner exception too; a work item that
    // the set did not read is a link without its state.
    [Fact]
    public void APatternIsTriedOnTheInnerExceptions()
    {
        const string Message = "System.InvalidOperationException: Checkout failed ---> Synthetic.Payments.GatewayException: Card issuer unavailable (code 51)";
        ErrorClassification errors = Classify([Failure("Checkout", Message)], new ErrorTriageInput
        {
            KnownIssues = [Entry(4400, patterns: ["Card issuer unavailable*"]), Entry(4401, patterns: ["*insufficient funds*"])],
        });
        ErrorKnownIssue issue = Assert.Single(Assert.Single(errors.KnownIssues));
        Assert.Equal((4400, (AdoTestBug?)null, false), (issue.Id, issue.Bug, issue.ClosedBeforeBuild));
    }

    // A work item that holds both signatures of a build that paired two wordings matches a later
    // build that shows one of them alone; one that holds the other wording's signature only does not.
    [Fact]
    public void AWorkItemWithBothSignaturesOfAPairedBuildMatchesEitherWording()
    {
        const string Welcome = "Assert.AreEqual failed. Expected:<Your cart is empty>. Actual:<Error>. ";
        const string Vide = "Assert.AreEqual failed. Expected:<Votre panier est vide>. Actual:<Erreur>. ";
        AdoTestFailure both = Failure("EmptyCart", [Attempt(1, 301, Welcome), Attempt(2, 302, Vide)]);
        ErrorClass paired = Assert.Single(ErrorClassifier.Classify([both], Grouping, BuiltInErrorRules.All,
            new GroupLanguageOptions { English = ["Tests_EN"], French = ["Tests_FR"] }).Classes);
        string english = Signature(Welcome), french = Signature(Vide);
        Assert.Equal(new[] { english, french }.Order(StringComparer.Ordinal), paired.Signatures);
        ErrorClassification later = Classify([Failure("EmptyCart", [Attempt(1, 302, Vide)])], new ErrorTriageInput
        {
            WorkItems = [Bug(5001, "Empty cart", tags: [.. paired.Signatures]), Bug(5002, "Empty cart, English", tags: [english])],
        });
        Assert.Equal([5001], Assert.Single(later.KnownIssues).Select(static issue => issue.Id));
    }

    // Closed before this build comes from a closing date before the queue time, never from the state
    // alone: a work item closed after the build was queued, or without a date, shows its state only.
    [Fact]
    public void ClosedBeforeThisBuildNeedsAClosingDateBeforeTheQueueTime()
    {
        string signature = Signature("Cart is empty");
        AdoTestBug Item(int id, bool open, DateTimeOffset? closed) => new()
        {
            Id = id, Title = "Cart", State = open ? "Active" : "Closed", IsOpen = open, ClosedDate = closed, Tags = [signature],
            WebUrl = new Uri(Collection, "_workitems/edit/" + id.ToString(CultureInfo.InvariantCulture)),
        };
        AdoTestBug[] items = [Item(6001, false, Queued.AddDays(-29)), Item(6002, false, Queued.AddHours(1)), Item(6003, false, null), Item(6004, true, null)];
        IReadOnlyList<ErrorKnownIssue> known = Assert.Single(Classify([Failure("Cart", "Cart is empty")], new ErrorTriageInput { WorkItems = items, QueueTime = Queued }).KnownIssues);
        Assert.Equal([(6001, true), (6002, false), (6003, false), (6004, false)], known.Select(static issue => (issue.Id, issue.ClosedBeforeBuild)));
        Assert.All(Assert.Single(Classify([Failure("Cart", "Cart is empty")], new ErrorTriageInput { WorkItems = items }).KnownIssues),
            static issue => Assert.False(issue.ClosedBeforeBuild));
    }

    // reporting.knownIssues is shared by every profile: an entry of another collection than the set's
    // binds nothing when a set is exported, even one that the map's pattern would match.
    [Fact]
    public void AMapEntryOfAnotherCollectionBindsNothingInAnOfflineExport()
    {
        AdoBuildTestFailureSet set = TestFailureReportFixture.Set("failed");
        KnownIssueOptions Everything(Uri collection) => new() { CollectionUri = collection, WorkItem = 4500, Patterns = ["*"] };
        TestFailureReportOptions Options(KnownIssueOptions entry) => new()
        {
            Culture = "en-US", SessionCulture = CultureInfo.GetCultureInfo("en-US"), GeneratedAt = TestFailureReportFixture.Clock, ToolkitVersion = "5.3.0-test",
            IncludeFlaky = true, KnownIssues = [entry],
        };
        TestFailureReportModel other = TestFailureReportModelBuilder.Build(set, Options(Everything(new Uri("https://ado.example.test/tfs/Collection%20B"))));
        Assert.NotEmpty(other.Errors.Classes);
        Assert.All(other.Errors.KnownIssues, static issues => Assert.Empty(issues));
        TestFailureReportModel own = TestFailureReportModelBuilder.Build(set, Options(Everything(set.CollectionUri)));
        Assert.All(own.Errors.KnownIssues, static issues => Assert.Equal(4500, Assert.Single(issues).Id));
    }

    private static IReadOnlyList<ErrorKnownIssue> Known(ErrorClassification errors, string line) =>
        errors.KnownIssues[Assert.Single(errors.Classes, error => error.Forms.Any(form => form.Line == line)).Id];

    // The signature of the one error of a test that fails with message in the English stage.
    private static string Signature(string message) =>
        Assert.Single(ErrorClassifier.Classify([Failure("Probe", message)], Grouping, BuiltInErrorRules.All).Classes).Signature;

    private static ErrorClassification Classify(IReadOnlyList<AdoTestFailure> failures, ErrorTriageInput triage) =>
        ErrorClassifier.Classify(failures, Grouping, BuiltInErrorRules.All, null, triage);

    private static KnownIssueOptions Entry(int workItem, string[]? signatures = null, string[]? patterns = null) => new()
    {
        CollectionUri = new Uri(Collection.AbsoluteUri.TrimEnd('/')), WorkItem = workItem, Signatures = signatures ?? [], Patterns = patterns ?? [],
    };

    private static AdoTestBug Bug(int id, string title, string[]? tags = null) => new()
    {
        Id = id, Title = title, State = "Active", WorkItemType = "Bug", IsOpen = true, Tags = tags ?? [],
        WebUrl = new Uri(Collection, "_workitems/edit/" + id.ToString(CultureInfo.InvariantCulture)),
    };

    private static AdoTestFailure Failure(string name, string message, params AdoTestBug[] bugs) => Failure(name, [Attempt(1, 301, message)], bugs);

    private static AdoTestFailure Failure(string name, AdoTestAttempt[] attempts, params AdoTestBug[] bugs) => new()
    {
        Ordinal = 1, ShortName = name, TestName = "Synthetic.Web.Tests.CartTests." + name, CollectionUri = Collection, Attempts = attempts, Bugs = bugs,
    };

    private static AdoTestAttempt Attempt(int number, int run, string message) => new()
    {
        Number = number, RunId = run, ResultId = 10 + number, Outcome = "Failed", OutcomeClass = AdoTestOutcomeClass.Failure, ErrorMessage = message,
        StackTrace = "   at Synthetic.Web.Pages.CartPage.CheckEmpty() in C:\\agent\\_work\\1\\s\\src\\Pages.cs:line 7",
    };

    private static AdoTestRun Run(int id, string stage) => new()
    {
        Id = id, Name = "UI tests", BuildId = 401, State = "Completed", StageName = stage, TeamProject = "Synthetic Web", CollectionUri = Collection,
    };
}
