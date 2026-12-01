using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AdoToolkit.Core.Configuration;
using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.Reporting.Highlighting;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Reporting.Errors;

// The signature of an error: its scheme and the start of the SHA-256 of its form's key, which holds
// nothing that changes from build to build. The vectors pin scheme 1: a change that moves one fails
// here, and once the scheme has shipped it is withdrawn or raises the scheme.
public sealed class ErrorSignatureIdTests
{
    private static readonly Uri Collection = new("https://ado.example.test/Collection/");

    [Fact]
    public void ASignatureIsTheSchemeAndTheStartOfTheSha256OfTheKey()
    {
        const string Key = "X|synthetic.shop.cartexception: cart \u0001n is empty";
        string expected = "e1-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Key)))[..16];
        Assert.Equal(expected, ErrorSignatureId.Of(Key));
        Assert.Equal(1, ErrorSignatureId.Scheme);
        Assert.Matches("^e1-[0-9a-f]{16}$", ErrorSignatureId.Of(string.Empty));
    }

    [Theory]
    [InlineData("e1-0123456789abcdef", 1)]
    [InlineData("e2-fedcba9876543210", 2)]
    [InlineData("e12-0123456789abcdef", 12)]
    public void ASignatureOfAnySchemeReadsAsOne(string text, int scheme)
    {
        Assert.True(ErrorSignatureId.TryParse(text, out int read));
        Assert.Equal(scheme, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("E1-0123456789abcdef")]
    [InlineData("e1-0123456789ABCDEF")]
    [InlineData("e0-0123456789abcdef")]
    [InlineData("e01-0123456789abcdef")]
    [InlineData("e-0123456789abcdef")]
    [InlineData("e1-0123456789abcde")]
    [InlineData("e1-0123456789abcdef0")]
    [InlineData("e1_0123456789abcdef")]
    [InlineData("e1-0123456789abcdeg")]
    [InlineData(" e1-0123456789abcdef")]
    [InlineData("e123456-0123456789abcdef")]
    public void OtherTextIsNoSignature(string? text)
    {
        Assert.False(ErrorSignatureId.TryParse(text, out int scheme));
        Assert.Equal(0, scheme);
    }

    // Each vector, classified as a report classifies it, keeps its key and its signature.
    [Fact]
    public void EveryVectorKeepsItsKeyAndSignature()
    {
        (Vector[] vectors, IReadOnlyList<ErrorRule> rules) = ReadVectors();
        ErrorClassification result = Classify(vectors, rules);
        List<string> moved = [];
        for (int index = 0; index < vectors.Length; index++)
        {
            ErrorSignature form = result.Profiles[index].Primary!.Latest.Form;
            if (!string.Equals(form.Key, vectors[index].Key, StringComparison.Ordinal) || !string.Equals(form.Id, vectors[index].Signature, StringComparison.Ordinal))
                moved.Add(vectors[index].Kind + ": \"key\": " + JsonSerializer.Serialize(form.Key) + ", \"signature\": \"" + form.Id + "\"");
        }
        Assert.True(moved.Count == 0, "Moved vectors:\n" + string.Join('\n', moved));
    }

    // Templates with and without the test's own frame, default messages with and without it, text,
    // a built-in rule and a configured rule.
    [Fact]
    public void TheVectorsCoverEveryKindOfKey()
    {
        string[] keys = [.. ReadVectors().Vectors.Select(static vector => vector.Key ?? string.Empty)];
        Assert.Contains(keys, static key => key.StartsWith("T|", StringComparison.Ordinal) && !key.Contains("|@", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("T|", StringComparison.Ordinal) && key.Contains("|@", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("D|", StringComparison.Ordinal) && key.Contains("|@", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("D|", StringComparison.Ordinal) && !key.Contains("|@", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("X|", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("R|b:", StringComparison.Ordinal));
        Assert.Contains(keys, static key => key.StartsWith("R|c:", StringComparison.Ordinal));
    }

    // A configured rule is keyed by its folded name, not by its place in the list: moved, or with
    // its name in other case, it keeps its signature.
    [Fact]
    public void AConfiguredRuleKeepsItsSignatureWhereverItIsInTheList()
    {
        ErrorRuleOptions home = new() { Name = "Home page down", Patterns = ["*Home page did not load*"] };
        ErrorRuleOptions cart = new() { Name = "Cart service down", Patterns = ["*Cart service*"] };
        const string Message = "Synthetic.Web.HomePageException: Home page did not load within 30 seconds";
        string first = Form(Message, BuiltInErrorRules.AfterConfigured([home, cart])).Id;
        Assert.Equal(first, Form(Message, BuiltInErrorRules.AfterConfigured([cart, home])).Id);
        Assert.Equal(first, Form(Message, BuiltInErrorRules.AfterConfigured([new ErrorRuleOptions { Name = "HOME PAGE DOWN", Patterns = home.Patterns }])).Id);
        Assert.NotEqual(first, Form("Synthetic.Web.CartException: Cart service is down", BuiltInErrorRules.AfterConfigured([home, cart])).Id);
    }

    [Theory]
    [InlineData("Synthetic.Web.Pages.CartPage.<OpenAsync>d__4.MoveNext")]
    [InlineData("Synthetic.Web.Pages.CartPage.<OpenAsync>d__5.MoveNext")]
    [InlineData("Synthetic.Web.Pages.CartPage.<OpenAsync>d__4`1.MoveNext")]
    [InlineData("Synthetic.Web.Pages.CartPage.<>c__DisplayClass4_0.<OpenAsync>b__0")]
    [InlineData("Synthetic.Web.Pages.CartPage.<>c.<OpenAsync>b__4_0")]
    [InlineData("Synthetic.Web.Pages.CartPage.<OpenAsync>g__WaitForCart|4_0")]
    [InlineData("Synthetic.Web.Pages.CartPage.<>c__DisplayClass4_0.<<OpenAsync>b__0>d.MoveNext")]
    [InlineData("Synthetic.Web.Pages.CartPage.<<OpenAsync>g__WaitForCart|4_0>d.MoveNext")]
    [InlineData("Synthetic.Web.Pages.CartPage.OpenAsync")]
    public void ACompilerNameGivesWayToTheMethodThatDeclaresIt(string method) =>
        Assert.Equal("Synthetic.Web.Pages.CartPage.OpenAsync", StackTraceLexer.DeclaringMethod(method));

    [Theory]
    [InlineData("Synthetic.Web.Pages.CartPage..ctor", "Synthetic.Web.Pages.CartPage..ctor")]
    [InlineData("Synthetic.Web.Pages.CartPage.<.ctor>b__0_0", "Synthetic.Web.Pages.CartPage..ctor")]
    [InlineData("Synthetic.Web.Pages.CartPage.<>c.<.cctor>b__9_0", "Synthetic.Web.Pages.CartPage..cctor")]
    [InlineData("Synthetic.Web.Pages.CartPage.Rows.<Items>d__5.MoveNext", "Synthetic.Web.Pages.CartPage.Rows.Items")]
    [InlineData("Synthetic.Web.Pages.Repository`1.Find[T]", "Synthetic.Web.Pages.Repository`1.Find[T]")]
    [InlineData("Synthetic.Web.Pages.<Broken", "Synthetic.Web.Pages.<Broken")]
    public void AnyOtherFrameKeepsItsMethod(string method, string declaring) => Assert.Equal(declaring, StackTraceLexer.DeclaringMethod(method));

    // A listed trace is remote text: a compiler name nested 100,000 deep is read in one pass, without
    // a copy or a call per level, whose cost would grow with the square of its length.
    [Fact]
    public void ADeeplyNestedNameIsReadInOnePass()
    {
        string method = "Synthetic.Web.Pages.CartPage." + new string('<', 100_000) + "Open" + new string('>', 100_000) + "d__4";
        long before = GC.GetAllocatedBytesForCurrentThread();
        string declaring = StackTraceLexer.DeclaringMethod(method);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("Synthetic.Web.Pages.CartPage.Open", declaring);
        Assert.InRange(allocated, 0, 16L * method.Length);
        Assert.Equal("Synthetic.Web.Pages.CartPage.Open", ErrorText.KeyFrameOf("Synthetic.Web.Tests.CartTests.Add", "   at " + method + "()"));
        Assert.Equal("Synthetic.Web.Pages.CartPage." + new string('<', 100_000) + "Open", StackTraceLexer.DeclaringMethod("Synthetic.Web.Pages.CartPage." + new string('<', 100_000) + "Open"));
    }

    // A located error keys on the test's own frame: the state machine of one build and of the next,
    // a lambda and a local function of the same method are one frame, and so one signature.
    [Fact]
    public void ALocatedErrorKeepsItsSignatureWhateverTheCompilerNamedItsFrame()
    {
        string[] frames = ["<OpenAsync>d__4.MoveNext", "<OpenAsync>d__5.MoveNext", "<>c__DisplayClass4_0.<OpenAsync>b__0", "<OpenAsync>g__WaitForCart|4_0"];
        ErrorClassification result = ErrorClassifier.Classify([.. frames.Select((frame, index) => Test("Ready" + index.ToString(CultureInfo.InvariantCulture),
            "Assert.IsTrue failed. ", "   at Synthetic.Web.Pages.CartPage." + frame + "() in C:\\agent\\_work\\1\\s\\CartPage.cs:line " + (80 + index).ToString(CultureInfo.InvariantCulture)))],
            PipelineGrouping.Create([Run(1)]), BuiltInErrorRules.All);
        ErrorClass error = Assert.Single(result.Classes);
        Assert.True(error.IsLocated);
        Assert.EndsWith("|@Synthetic.Web.Pages.CartPage.OpenAsync", Assert.Single(error.Forms).Key, StringComparison.Ordinal);
        Assert.Equal(error.Signature, Assert.Single(error.Signatures));
        // Another method is another error.
        ErrorClassification other = ErrorClassifier.Classify([Test("Ready", "Assert.IsTrue failed. ", "   at Synthetic.Web.Pages.CartPage.<CloseAsync>d__4.MoveNext()")],
            PipelineGrouping.Create([Run(1)]), BuiltInErrorRules.All);
        Assert.NotEqual(error.Signature, Assert.Single(other.Classes).Signature);
    }

    // Two wordings that pairing joined are one error with two signatures, one per wording, the first in
    // ordinal order its signature; each wording alone, in another build, has its own.
    [Fact]
    public void TwoWordingsGiveTwoSignaturesAndOneClass()
    {
        const string Welcome = "Assert.AreEqual failed. Expected:<Welcome>. Actual:<Error>. ";
        const string Bienvenue = "Échec de Assert.AreEqual. Attendu : <Bienvenue>, Réel : <Erreur>. ";
        const string Trace = "   at Synthetic.Web.Pages.HomePage.CheckTitle() in C:\\agent\\_work\\1\\s\\HomePage.cs:line 42";
        AdoTestFailure test = new()
        {
            Ordinal = 1, ShortName = "Title", TestName = "Synthetic.Web.Tests.Title", Classification = AdoTestFailureClassification.Failed, CollectionUri = Collection,
            Attempts = [Attempt(1, 301, Welcome, Trace), Attempt(2, 302, Bienvenue, Trace.Replace("   at ", "   à ", StringComparison.Ordinal))],
        };
        ErrorClassification result = ErrorClassifier.Classify([test], PipelineGrouping.Create([Run(301, "Tests_EN"), Run(302, "Tests_FR")]), BuiltInErrorRules.All);
        ErrorClass error = Assert.Single(result.Classes);
        Assert.Equal(2, error.Forms.Count);
        Assert.Equal(error.Forms.Select(static form => form.Id).Order(StringComparer.Ordinal), error.Signatures);
        Assert.Equal(error.Signatures[0], error.Signature);
        Assert.Equal(Form(Welcome, []).Id, error.Forms[0].Id);
        Assert.Equal(Form(Bienvenue, []).Id, error.Forms[1].Id);
    }

    private static ErrorSignature Form(string message, IReadOnlyList<ErrorRule> rules) =>
        ErrorForms.Read(ErrorText.ScannedLines(message), null, rules).Form;

    private static ErrorClassification Classify(IReadOnlyList<Vector> vectors, IReadOnlyList<ErrorRule> rules) =>
        ErrorClassifier.Classify([.. vectors.Select(static vector => Test(vector.Test, vector.Message, vector.Trace, vector.Test))], PipelineGrouping.Create([Run(1)]), rules);

    private static (Vector[] Vectors, IReadOnlyList<ErrorRule> Rules) ReadVectors()
    {
        using JsonDocument document = JsonDocument.Parse(ParserFixture.Read("Errors/signature-vectors.json"));
        JsonElement root = document.RootElement;
        Assert.Equal(ErrorSignatureId.Scheme, root.GetProperty("scheme").GetInt32());
        ErrorRuleOptions[] configured = [.. root.GetProperty("rules").EnumerateArray().Select(static rule => new ErrorRuleOptions
        {
            Name = rule.GetProperty("name").GetString()!, Patterns = [.. rule.GetProperty("patterns").EnumerateArray().Select(static pattern => pattern.GetString()!)],
            Generic = rule.GetProperty("generic").GetBoolean(),
        })];
        Vector[] vectors = [.. root.GetProperty("vectors").EnumerateArray().Select(static vector => new Vector(
            vector.GetProperty("kind").GetString()!, vector.GetProperty("test").GetString()!, vector.GetProperty("message").GetString()!,
            vector.GetProperty("trace").GetString(), vector.GetProperty("key").GetString(), vector.GetProperty("signature").GetString()))];
        return (vectors, BuiltInErrorRules.AfterConfigured(configured));
    }

    private static AdoTestFailure Test(string name, string message, string? trace, string? testName = null) => new()
    {
        Ordinal = 1, ShortName = name, TestName = testName ?? "Synthetic.Web.Tests." + name, Classification = AdoTestFailureClassification.Failed,
        CollectionUri = Collection, Attempts = [Attempt(1, 1, message, trace)],
    };

    private static AdoTestAttempt Attempt(int number, int run, string message, string? trace) => new()
    {
        Number = number, RunId = run, ResultId = 10 + number, Outcome = "Failed", OutcomeClass = AdoTestOutcomeClass.Failure, ErrorMessage = message, StackTrace = trace,
    };

    private static AdoTestRun Run(int id, string? stage = null) => new()
    {
        Id = id, Name = "UI tests", BuildId = 401, State = "Completed", StageName = stage, TeamProject = "Shop", CollectionUri = Collection,
        StartedDate = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.Zero).AddMinutes(id),
    };

    private sealed record Vector(string Kind, string Test, string Message, string? Trace, string? Key, string? Signature);
}
