using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Reporting.Errors;

// The form of one message: the catalog's templates in both languages, the default messages of the
// runtime, the rules, and the tokenized key line. The messages are those the frameworks produced
// under en-US and fr-FR (see ErrorTemplates), with synthetic values.
public sealed class ErrorFormsTests
{
    private const string Frame = "Synthetic.Web.Pages.CheckoutPage.Submit";
    // Playwright's action timeout as NUnit and xUnit print it: the call log of 1.41.2, each entry as
    // the driver logged it, and that of 1.63.0, compressed, with other retries.
    private const string Timeout1412 = "System.TimeoutException : Timeout 30000ms exceeded.\r\nCall log:\r\n  - waiting for Locator(\"#place-order\")\r\n"
        + "  -   locator resolved to <button id=\"place-order\">Place order</button>\r\n  - attempting click action\r\n"
        + "  -   waiting for element to be visible, enabled and stable\r\n  -   element is not visible\r\n  - retrying click action, attempt #1";
    private const string Timeout1630 = "System.TimeoutException : Timeout 30000ms exceeded.\r\nCall log:\r\n  - waiting for Locator(\"#place-order\")\r\n"
        + "    - locator resolved to <button id=\"place-order\">Place order</button>\r\n  - attempting click action\r\n"
        + "    3 × waiting for element to be visible, enabled and stable\r\n      - element is not visible\r\n    - retrying click action\r\n"
        + "      - waiting 500ms";
    // An assertion of 1.41.2, and one of 1.63.0 whose driver message carries the expected value.
    private const string Expect1412 = "Microsoft.Playwright.PlaywrightException : Locator expected to have text 'Order placed'\r\nBut was: 'Payment declined' \r\n"
        + "Call log:\r\n  - LocatorAssertions.ToHaveTextAsync with timeout 5000ms\r\n  - waiting for Locator(\"#status\")\r\n"
        + "  -   locator resolved to <p id=\"status\">Payment declined</p>\r\n  -   unexpected value \"Payment declined\"";
    private const string Expect1630 = "Microsoft.Playwright.PlaywrightException : Locator expected to have text\r\nError: element(s) not found 'Order placed'\r\n"
        + "But was: 'null' \r\nCall log:\r\n  - Expect \"ToHaveTextAsync\" with timeout 5000ms\r\n  - waiting for Locator(\"#status\")";

    [Theory]
    // MSTest 2.2.10 and 3.11.1.
    [InlineData("Assert.AreEqual failed. Expected:<Welcome>. Actual:<Error>. ", "MsTestAreEqual", "English")]
    [InlineData("Échec de Assert.AreEqual. Attendu : <Welcome>, Réel : <Error>. ", "MsTestAreEqual", "French")]
    [InlineData("Assert.AreEqual failed. Expected:<welcome>. Case is different for actual value:<Welcome>. ", "MsTestAreEqualCase", "English")]
    [InlineData("Échec de Assert.AreEqual. Attendu :<welcome>. La casse est différente pour la valeur réelle :<Welcome>. ", "MsTestAreEqualCase", "French")]
    [InlineData("Assert.AreNotEqual failed. Expected any value except:<Error>. Actual:<Error>. ", "MsTestAreNotEqual", "English")]
    [InlineData("Échec de Assert.AreNotEqual. Toute valeur attendue sauf :<Error>. Réel :<Error>. ", "MsTestAreNotEqual", "French")]
    [InlineData("Assert.IsInstanceOfType failed.  Expected type:<System.Int32>. Actual type:<System.String>.", "MsTestInstanceOf", "English")]
    [InlineData("Échec de Assert.IsInstanceOfType. Type attendu :<System.Int32>. Type réel :<System.String>.", "MsTestInstanceOf", "French")]
    [InlineData("StringAssert.Contains failed. String 'Error' does not contain string 'Welcome'. .", "MsTestStringAssert", "English")]
    [InlineData("Échec de StringAssert.Contains. La chaîne 'Error' ne contient pas la chaîne 'Welcome'. .", "MsTestStringAssert", "French")]
    [InlineData("Assert.IsTrue failed. Banner shown", "MsTestCondition", "English")]
    [InlineData("Échec de Assert.IsTrue. Banner shown", "MsTestCondition", "French")]
    [InlineData("Assert.AreEqual failed. Expected string length 7 but was 5.\r\nExpected: \"Welcome\"\r\nBut was:  \"Error\"\r\n-----------^", "MsTestAreEqualStrings", "English")]
    [InlineData("Échec de Assert.AreEqual. La longueur de chaîne attendue 7 mais était 5.\r\nAttendu :       \"Welcome\"\r\nMais c'était :  \"Error\"\r\n-----------------^", "MsTestAreEqualStrings", "French")]
    [InlineData("Test 'SubmitOrder' exceeded execution timeout period.", "MsTestTimeout", "English")]
    [InlineData("Le test 'SubmitOrder' a dépassé le délai d'attente de l'exécution.", "MsTestTimeout", "French")]
    [InlineData("Test 'SubmitOrder' timed out after 5000ms", "MsTestTimedOut", "English")]
    [InlineData("Le test « SubmitOrder » a expiré après 5000 ms", "MsTestTimedOut", "French")]
    // MSTest 4.4.1: the summary is in the culture's language, the labels in English.
    [InlineData("Assertion failed. Expected strings to be equal.\r\nStrings have different lengths (expected: 7, actual: 5) and differ at 1 location(s). First difference at index 0.\r\n\r\nexpected:   \"Welcome\"\r\nactual:     \"Error\"\r\ndifference: -^\r\n\r\nAssert.AreEqual(expected, actual)", "MsTest4.AreEqualStrings", "English")]
    [InlineData("Assertion failed. Les chaînes attendues doivent être égales.\r\nLes chaînes ont des longueurs différentes (attendues : 7, réelles : 5) et diffèrent à 1 emplacement(s). Première différence à l’indice 0.\r\n\r\nexpected:   \"Welcome\"\r\nactual:     \"Error\"\r\ndifference: -^\r\n\r\nAssert.AreEqual(expected, actual)", "MsTest4.AreEqualStrings", "French")]
    [InlineData("Assertion failed. Condition attendue pour être true.\r\n\r\nactual: false\r\n\r\nAssert.IsTrue(shown)", "MsTest4.IsTrue", "French")]
    [InlineData("Assertion failed. Expected value to be of type Int32 (or derived).\r\n\r\nexpected type: System.Int32 (or derived)\r\nactual type:   System.String\r\n\r\nAssert.IsInstanceOfType(actual)", "MsTest4.IsInstanceOfType", "Neutral")]
    [InlineData("Assertion failed.\r\nBoom", "MsTest4.Fail", "Neutral")]
    // xUnit 2.9.3 and v3 4.0.1, NUnit 3.14.0 and 4.6.1, Selenium 4.50.0: English only.
    [InlineData("Assert.Equal() Failure: Strings differ\r\n           ↓ (pos 0)\r\nExpected: \"Welcome\"\r\nActual:   \"Error\"\r\n           ↑ (pos 0)", "Xunit.equal", "Neutral")]
    [InlineData("Assert.Contains() Failure: Sub-string not found\r\nString:    \"Error\"\r\nNot found: \"Welcome\"", "Xunit.contains", "Neutral")]
    [InlineData("  Expected string length 7 but was 5. Strings differ at index 0.\r\n  Expected: \"Welcome\"\r\n  But was:  \"Error\"\r\n  -----------^\r\n", "NUnit.Constraint", "Neutral")]
    [InlineData("  Assert.That(actual, Is.EqualTo(expected))\r\n  Expected: 1\r\n  But was:  2\r\n", "NUnit.Constraint", "Neutral")]
    [InlineData("OpenQA.Selenium.WebDriverTimeoutException: Timed out after 30 seconds: element #submit not visible", "Selenium.WaitTimeout", "Neutral")]
    // Microsoft.Playwright 1.41.2 and 1.63.0: English only.
    [InlineData(Timeout1412, "Playwright.Timeout", "Neutral")]
    [InlineData(Timeout1630, "Playwright.Timeout", "Neutral")]
    [InlineData("System.TimeoutException : Timeout 30000ms exceeded while waiting for event \"download\"", "Playwright.Timeout", "Neutral")]
    [InlineData(Expect1412, "Playwright.Expect", "Neutral")]
    [InlineData(Expect1630, "Playwright.Expect", "Neutral")]
    [InlineData("Microsoft.Playwright.PlaywrightException : Locator expected to be visible\r\nError: element(s) not found \r\nCall log:\r\n  - Expect \"ToBeVisibleAsync\" with timeout 5000ms\r\n  - waiting for GetByRole(AriaRole.Button, new() { Name = \"Place order\" })",
        "Playwright.Expect", "Neutral")]
    [InlineData("Test method Synthetic.Shop.CheckoutTests.PlaceOrder threw exception: \r\nMicrosoft.Playwright.PlaywrightException: Page title expected to be 'Order placed'\r\nBut was: 'Checkout' \r\nCall log:\r\n  - PageAssertions.ToHaveTitleAsync with timeout 5000ms\r\n  - waiting for Locator(\":root\")",
        "Playwright.Expect", "Neutral")]
    public void EachFrameworkTextIsATemplateOfItsLanguage(string message, string template, string language)
    {
        ErrorSignature form = Form(message);
        Assert.Equal(template, form.TemplateId);
        Assert.Equal(Enum.Parse<ErrorLanguage>(language), form.Language);
        Assert.Null(form.Rule);
    }

    // The English and French forms of one template line their slots up: the same values give one form.
    [Theory]
    [InlineData("Assert.AreEqual failed. Expected:<1>. Actual:<2>. ", "Échec de Assert.AreEqual. Attendu : <1>, Réel : <2>. ")]
    [InlineData("Assert.IsTrue failed. Banner shown", "Échec de Assert.IsTrue. Banner shown")]
    [InlineData("Test method A.B threw exception: \r\nSystem.InvalidOperationException: Shop is closed", "La méthode de test A.B a levé une exception : \r\nSystem.InvalidOperationException: Shop is closed")]
    [InlineData("Initialization method A.Setup threw exception. System.InvalidOperationException: Shop is closed.",
        "La méthode Initialization A.Setup a levé une exception. System.InvalidOperationException: Shop is closed.")]
    [InlineData("Class Initialization method A.Setup threw exception. System.InvalidOperationException: Shop is closed.",
        "La méthode de classe Initialization A.Setup a levé une exception. System.InvalidOperationException : Shop is closed.")]
    public void TheEnglishAndFrenchFormsOfOneTemplateAreOneForm(string english, string french)
    {
        Assert.Equal(Form(english).Key, Form(french).Key);
        Assert.Equal(Form(english).Layout, Form(french).Layout);
    }

    [Theory]
    // M4: the actual value only varies.
    [InlineData("Assert.AreEqual failed. Expected:<Welcome>. Actual:<Error>. ", "Assert.AreEqual failed. Expected:<Welcome>. Actual:<Loading>. ")]
    // M5: numbers are slots.
    [InlineData("System.TimeoutException: Timed out after 3000 ms", "System.TimeoutException: Timed out after 30000 ms")]
    // M8: xUnit's actual value is on its own line.
    [InlineData("Assert.Equal() Failure: Values differ\r\nExpected: 5\r\nActual:   3", "Assert.Equal() Failure: Values differ\r\nExpected: 5\r\nActual:   4")]
    // M9: case, accents, apostrophes and spaces.
    [InlineData("L'élément Panier vide est absent", "L’ELEMENT  PANIER VIDE EST ABSENT")]
    // The same assertion in MSTest 3.x's string form, whatever the lengths.
    [InlineData("Assert.AreEqual failed. Expected string length 7 but was 5.\r\nExpected: \"Welcome\"\r\nBut was:  \"Error\"",
        "Assert.AreEqual failed. String lengths are both 7 but differ at index 0.\r\nExpected: \"Welcome\"\r\nBut was:  \"Bonsoir\"")]
    // The leading type with NUnit's and xUnit's spacing and with MSTest's.
    [InlineData("System.InvalidOperationException : Sign-in was refused", "System.InvalidOperationException: Sign-in was refused")]
    // A hexadecimal ID after an underscore, a drive path with forward slashes, a time with AM or PM.
    [InlineData("System.InvalidOperationException: Order ord_8f3a2b1c was not found", "System.InvalidOperationException: Order ord_c41d9e07 was not found")]
    [InlineData("System.IO.FileNotFoundException: Could not find file 'C:/agent/_work/3/s/data/seed.json'.", "System.IO.FileNotFoundException: Could not find file 'D:/b/w/12/s/data/seed.json'.")]
    [InlineData("Assert.Fail failed. No delivery slot at 11/30/2026 9:15:00 AM", "Assert.Fail failed. No delivery slot at 11/30/2026 2:45:00 PM")]
    public void FormsThatDifferInValuesOnlyAreOneForm(string first, string second) => Assert.Equal(Form(first).Key, Form(second).Key);

    // A text that only looks like a value stays part of the form: an ID after an underscore without a
    // digit or shorter than eight, and a word after a time that is not AM or PM.
    [Theory]
    [InlineData("System.InvalidOperationException: Order ord_deadbeef was not found", "System.InvalidOperationException: Order ord_cafebabe was not found")]
    [InlineData("System.InvalidOperationException: Order ord_8f3a was not found", "System.InvalidOperationException: Order ord_c41d was not found")]
    [InlineData("Assert.Fail failed. No delivery slot at 9:15 AM", "Assert.Fail failed. No delivery slot at 9:15 sharp")]
    public void TextsThatOnlyLookLikeValuesStayApart(string first, string second) => Assert.NotEqual(Form(first).Key, Form(second).Key);

    [Theory]
    // A1: the expected value identifies the assertion.
    [InlineData("Assert.AreEqual failed. Expected:<Welcome>. Actual:<Error>. ", "Assert.AreEqual failed. Expected:<Cart>. Actual:<Error>. ")]
    // A2: quoted text outside a template stays part of the form.
    [InlineData("OpenQA.Selenium.NoSuchElementException: no such element: Unable to locate element: {\"method\":\"css selector\",\"selector\":\"#submit\"}",
        "OpenQA.Selenium.NoSuchElementException: no such element: Unable to locate element: {\"method\":\"css selector\",\"selector\":\"#cancel\"}")]
    // A8: other text.
    [InlineData("Expected 4 results", "Expected 4 items")]
    // A11: the type is part of the line.
    [InlineData("Synthetic.FooException: boom", "Synthetic.BarException: boom")]
    // The error a setup wrapper names identifies it, not the setup.
    [InlineData("Class Initialization method A.Setup threw exception. System.InvalidOperationException: Shop is closed.",
        "Class Initialization method A.Setup threw exception. System.InvalidOperationException: Shop is open.")]
    // A16: a custom message of a type that has a default one stays part of the form.
    [InlineData("System.OperationCanceledException: Simulated stop", "System.OperationCanceledException: Lock lost")]
    // The test author's message identifies the assertion; so does xUnit's expected value.
    [InlineData("Assert.IsTrue failed. Banner shown", "Assert.IsTrue failed. Footer shown")]
    [InlineData("Assert.Equal() Failure: Strings differ\r\nExpected: \"Welcome\"\r\nActual:   \"Error\"", "Assert.Equal() Failure: Strings differ\r\nExpected: \"Cart\"\r\nActual:   \"Error\"")]
    public void FormsThatDifferInWhatIdentifiesThemStayApart(string first, string second) => Assert.NotEqual(Form(first, Frame).Key, Form(second, Frame).Key);

    // A5, A6 and A7: a form with no identifying text is told apart by the test's own frame, and keys on
    // its text alone when there is no frame.
    [Theory]
    [InlineData("Assert.IsTrue failed. ")]
    [InlineData("Échec de Assert.IsTrue. ")]
    [InlineData("OpenQA.Selenium.WebDriverTimeoutException: Timed out after 30 seconds")]
    [InlineData("System.NullReferenceException: Object reference not set to an instance of an object.")]
    [InlineData("Assert.True() Failure\r\nExpected: True\r\nActual:   False")]
    [InlineData("  Expected: True\r\n  But was:  False\r\n")]
    // A Playwright timeout or assertion whose message kept no call log, and names no value.
    [InlineData("System.TimeoutException : Timeout 30000ms exceeded.")]
    [InlineData("Microsoft.Playwright.PlaywrightException : Locator expected to be visible")]
    public void AFormWithNoIdentifyingTextIsLocatedByTheOwnFrame(string message)
    {
        ErrorSignature here = Form(message, Frame), there = Form(message, "Synthetic.Web.Pages.LoginPage.Open"), nowhere = Form(message);
        Assert.True(here.IsLocated);
        Assert.NotEqual(here.Key, there.Key);
        Assert.Equal(here.FramelessKey, there.FramelessKey);
        Assert.False(nowhere.IsLocated);
        Assert.Equal(here.FramelessKey, nowhere.Key);
    }

    // An expected value that says nothing, a number, true, false, null or empty, with no message of the
    // test's own, is no identity: the test's own frame tells such assertions apart, and the number
    // stays a value.
    [Theory]
    [InlineData("Assert.AreEqual failed. Expected:<True>. Actual:<False>. ", "Assert.AreEqual failed. Expected:<True>. Actual:<False>. ")]
    [InlineData("Assert.AreEqual failed. Expected:<200>. Actual:<500>. ", "Assert.AreEqual failed. Expected:<404>. Actual:<500>. ")]
    [InlineData("Échec de Assert.AreEqual. Attendu : <200>, Réel : <500>. ", "Assert.AreEqual failed. Expected:<200>. Actual:<404>. ")]
    [InlineData("Assert.AreEqual failed. Expected:<>. Actual:<Cart>. ", "Assert.AreEqual failed. Expected:<>. Actual:<Basket>. ")]
    [InlineData("Assert.AreNotEqual failed. Expected any value except:<null>. Actual:<null>. ", "Assert.AreNotEqual failed. Expected any value except:<null>. Actual:<null>. ")]
    // MSTest writes null as (null), in its English and French resources alike.
    [InlineData("Assert.AreEqual failed. Expected:<(null)>. Actual:<admin>. ", "Assert.AreEqual failed. Expected:<(null)>. Actual:<SAVE10>. ")]
    [InlineData("Échec de Assert.AreEqual. Attendu : <(null)>, Réel : <admin>. ", "Assert.AreEqual failed. Expected:<(null)>. Actual:<SAVE10>. ")]
    [InlineData("Assert.Equal() Failure: Values differ\r\nExpected: 5\r\nActual:   3", "Assert.Equal() Failure: Values differ\r\nExpected: 12\r\nActual:   0")]
    [InlineData("  Expected: 3\r\n  But was:  0\r\n", "  Expected: 4\r\n  But was:  0\r\n")]
    public void ABareExpectedValueIsLocatedByTheOwnFrame(string first, string second)
    {
        ErrorSignature here = Form(first, Frame);
        Assert.True(here.IsLocated);
        Assert.Equal(here.Key, Form(second, Frame).Key);
        Assert.NotEqual(here.Key, Form(first, "Synthetic.Web.Pages.LoginPage.Open").Key);
    }

    // A message of the test's own, or a value with letters, identifies the assertion, and MSTest 4's
    // and NUnit 4's call as written does in place of the frame.
    [Fact]
    public void ABareValueWithAMessageOrACallIsNotLocated()
    {
        Assert.False(Form("Assert.AreEqual failed. Expected:<True>. Actual:<False>. Cart is empty", Frame).IsLocated);
        Assert.False(Form("Assert.AreEqual failed. Expected:<Welcome>. Actual:<Error>. ", Frame).IsLocated);
        Assert.False(Form("  Cart count\r\n  Expected: 3\r\n  But was:  0\r\n", Frame).IsLocated);
        const string Modern = "Assertion failed. Expected values to be equal.\r\n\r\nexpected: 25\r\nactual:   20\r\n\r\nAssert.AreEqual(25, total)";
        ErrorSignature modern = Form(Modern, Frame);
        Assert.False(modern.IsLocated);
        Assert.Equal(modern.Key, Form(Modern.Replace("actual:   20", "actual:   21", StringComparison.Ordinal), "Synthetic.Web.Pages.LoginPage.Open").Key);
        Assert.NotEqual(modern.Key, Form(Modern.Replace("(25, total)", "(25, subtotal)", StringComparison.Ordinal), Frame).Key);
        const string Constraint = "  Assert.That(count, Is.EqualTo(3))\r\n  Expected: 3\r\n  But was:  0\r\n";
        Assert.False(Form(Constraint, Frame).IsLocated);
        Assert.NotEqual(Form(Constraint, Frame).Key, Form(Constraint.Replace("(count,", "(rows,", StringComparison.Ordinal), Frame).Key);
    }

    // MSTest 4.x and NUnit 4.x write the call as written: it tells two conditions apart without a frame.
    [Theory]
    [InlineData("Assertion failed. Expected condition to be true.\r\n\r\nactual: false\r\n\r\nAssert.IsTrue(shown)", "Assertion failed. Expected condition to be true.\r\n\r\nactual: false\r\n\r\nAssert.IsTrue(isLoggedIn)")]
    [InlineData("  Assert.That(shown, Is.True)\r\n  Expected: True\r\n  But was:  False\r\n", "  Assert.That(isLoggedIn, Is.True)\r\n  Expected: True\r\n  But was:  False\r\n")]
    public void TheCallTellsTwoConditionsApart(string first, string second)
    {
        Assert.False(Form(first, Frame).IsLocated);
        Assert.NotEqual(Form(first, Frame).Key, Form(second, Frame).Key);
    }

    // MSTest 4.x: the expected value identifies, the actual value varies, in both languages.
    [Fact]
    public void ModernAssertionsKeyOnTheExpectedValue()
    {
        const string English = "Assertion failed. Expected strings to be equal.\r\nStrings have different lengths (expected: 7, actual: 5) and differ at 1 location(s). "
            + "First difference at index 0.\r\n\r\nexpected:   \"Welcome\"\r\nactual:     \"Error\"\r\ndifference: -^\r\n\r\nAssert.AreEqual(expected, actual)";
        const string French = "Assertion failed. Les chaînes attendues doivent être égales.\r\nLes chaînes ont des longueurs différentes (attendues : 7, réelles : 6) et "
            + "diffèrent à 1 emplacement(s). Première différence à l’indice 0.\r\n\r\nexpected:   \"Welcome\"\r\nactual:     \"Erreur\"\r\ndifference: -^\r\n\r\nAssert.AreEqual(expected, actual)";
        Assert.Equal(Form(English).Key, Form(French).Key);
        Assert.NotEqual(Form(English).Key, Form(English.Replace("expected:   \"Welcome\"", "expected:   \"Cart\"", StringComparison.Ordinal)).Key);
        // The test author's message, on its own line, identifies too.
        Assert.NotEqual(Form(English).Key, Form(English.Replace("index 0.\r\n", "index 0.\r\nTitle of the home page\r\n", StringComparison.Ordinal)).Key);
    }

    // A test author's line identifies the form, so the form shows it too, and the leading exception
    // type that a heading shows apart lies on the form's own first line.
    [Theory]
    [InlineData("  Cart should be empty\r\n  Expected: 0\r\n  But was:  3\r\n", "Cart should be empty · Expected: 0 · But was:  3")]
    [InlineData("System.Net.Http.HttpRequestException: Connection refused\n  Expected: 0\n  But was:  3",
        "System.Net.Http.HttpRequestException: Connection refused · Expected: 0 · But was:  3")]
    [InlineData("Assertion failed. Expected values to differ.\r\nTitle of the home page\r\n\r\nnotExpected: \"Welcome\"\r\nactual:      \"Welcome\"\r\n\r\nAssert.AreNotEqual(title, actual)",
        "Assertion failed. Expected values to differ. · Title of the home page · notExpected: \"Welcome\" · actual:      \"Welcome\" · Assert.AreNotEqual(title, actual)")]
    // Playwright: what identifies comes first, the expected value beside the assertion, the call log's
    // target after it, then the actual value and the driver's message.
    [InlineData(Timeout1630, "System.TimeoutException : Timeout 30000ms exceeded. · waiting for Locator(\"#place-order\")")]
    [InlineData(Expect1630,
        "Microsoft.Playwright.PlaywrightException : Locator expected to have text 'Order placed' · waiting for Locator(\"#status\") · But was: 'null' · Error: element(s) not found")]
    [InlineData("Microsoft.Playwright.PlaywrightException : Cart badge after adding an item\r\nshould count it\r\n\r\nLocator expected to have text '1'\r\nBut was: '0' \r\nCall log:\r\n  - Expect \"ToHaveTextAsync\" with timeout 5000ms\r\n  - waiting for Locator(\"#cart-badge\")",
        "Microsoft.Playwright.PlaywrightException : Cart badge after adding an item · should count it · Locator expected to have text '1' · waiting for Locator(\"#cart-badge\") · But was: '0'")]
    public void TheLinesThatIdentifyAFormAreTheLinesItShows(string message, string line)
    {
        ErrorSignature form = Form(message);
        Assert.Equal(line, form.Line);
        Assert.True(form.PrefixLength <= form.Line.Length);
        if (form.PrefixType is { } type) Assert.StartsWith(type, form.Line, StringComparison.Ordinal);
    }

    // A setup or cleanup wrapper of MSTest 2.2.10, 3.11.1 and 4.4.1, in both languages, or of NUnit is
    // read through: the error it wraps is the form, MSTest's closing period or "Aborting test
    // execution." and a cleanup's stack trace aside, and the method that failed is a value that shows
    // after the error. MSTest's wrapper tells the language; NUnit writes English only.
    [Theory]
    [InlineData("Initialization method Synthetic.Web.CheckoutTests.Init threw exception. System.InvalidOperationException: Shop is closed.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.Init", "English")]
    [InlineData("La méthode Initialization Synthetic.Web.CheckoutTests.Init a levé une exception. System.InvalidOperationException: Shop is closed.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.Init", "French")]
    [InlineData("Class Initialization method Synthetic.Web.CheckoutTests.ClassInit threw exception. System.InvalidOperationException: Shop is closed.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.ClassInit", "English")]
    [InlineData("La méthode de classe Initialization Synthetic.Web.CheckoutTests.ClassInit a levé une exception. System.InvalidOperationException : Shop is closed.",
        "System.InvalidOperationException : Shop is closed", "Synthetic.Web.CheckoutTests.ClassInit", "French")]
    [InlineData("Assembly Initialization method Synthetic.Web.Setup.AssemblyInit threw exception. System.InvalidOperationException: Shop is closed. Aborting test execution.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.Setup.AssemblyInit", "English")]
    [InlineData("La méthode d'assembly Initialization Synthetic.Web.Setup.AssemblyInit a levé une exception. System.InvalidOperationException : Shop is closed. Abandon de l'exécution de tests.",
        "System.InvalidOperationException : Shop is closed", "Synthetic.Web.Setup.AssemblyInit", "French")]
    // 3.11.1 and 4.4.1 write the exception as one text; 2.2.10 writes its type and message, which reads the same.
    [InlineData("TestCleanup method Synthetic.Web.CheckoutTests.Cleanup threw exception. System.InvalidOperationException: Shop is closed.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.Cleanup", "English")]
    [InlineData("La méthode TestCleanup Synthetic.Web.CheckoutTests.Cleanup a levé une exception. System.InvalidOperationException: Shop is closed.",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.Cleanup", "French")]
    [InlineData("Class Cleanup method Synthetic.Web.CheckoutTests.ClassCleanup failed. Error Message: System.InvalidOperationException: Shop is closed. Stack Trace:    at Synthetic.Web.CheckoutTests.ClassCleanup() in C:\\agent\\_work\\1\\s\\CheckoutTests.cs:line 12",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.ClassCleanup", "English")]
    [InlineData("La méthode de classe Cleanup Synthetic.Web.CheckoutTests.ClassCleanup a échoué. Message d'erreur : System.InvalidOperationException: Shop is closed. Trace de la pile :    à Synthetic.Web.CheckoutTests.ClassCleanup() dans C:\\agent\\_work\\1\\s\\CheckoutTests.cs:ligne 12",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.CheckoutTests.ClassCleanup", "French")]
    [InlineData("Assembly Cleanup method Synthetic.Web.Setup.AssemblyCleanup failed. Error Message: System.InvalidOperationException: Shop is closed. StackTrace:\r\n   at Synthetic.Web.Setup.AssemblyCleanup() in C:\\agent\\_work\\1\\s\\Setup.cs:line 30",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.Setup.AssemblyCleanup", "English")]
    [InlineData("La méthode Cleanup d'assembly Synthetic.Web.Setup.AssemblyCleanup a échoué. Message d'erreur : System.InvalidOperationException: Shop is closed. StackTrace :\r\n   à Synthetic.Web.Setup.AssemblyCleanup() dans C:\\agent\\_work\\1\\s\\Setup.cs:ligne 30",
        "System.InvalidOperationException: Shop is closed", "Synthetic.Web.Setup.AssemblyCleanup", "French")]
    [InlineData("SetUp : System.InvalidOperationException : Shop is closed", "System.InvalidOperationException : Shop is closed", null, "Neutral")]
    [InlineData("TearDown : System.InvalidOperationException : Shop is closed", "System.InvalidOperationException : Shop is closed", null, "Neutral")]
    [InlineData("OneTimeSetUp: System.InvalidOperationException : Shop is closed", "System.InvalidOperationException : Shop is closed", null, "Neutral")]
    public void ASetupWrapperIsReadThroughWithItsMethodAsAValue(string message, string wrapped, string? method, string language)
    {
        (ErrorSignature form, ErrorLanguage evidence) = ErrorForms.Read(ErrorText.ScannedLines(message), Frame, []);
        Assert.Equal(Form(wrapped, Frame).Key, form.Key);
        Assert.Equal(Enum.Parse<ErrorLanguage>(language), evidence);
        Assert.StartsWith(wrapped + " · ", form.Line, StringComparison.Ordinal);
        if (method is null) Assert.DoesNotContain(form.Parts, static part => part.Slot == ErrorTemplates.WrapperSlot);
        else Assert.Equal(method, Assert.Single(form.Parts, static part => part.Slot == ErrorTemplates.WrapperSlot).Text);
        // A rule reads the error it wraps.
        ErrorRule rule = new("Shop closed", ["*Shop is closed"], true);
        Assert.Same(rule, Form(message, Frame, [rule]).Rule);
    }

    // A12 reversed: one error in two setups, or in a setup and a test, is one error, and the setup
    // shows in Values. Two errors with no identifying text in two setups stay apart by their frames.
    [Fact]
    public void OneErrorInTwoSetupsIsOneError()
    {
        const string First = "Class Initialization method Synthetic.Web.CartTests.Setup threw exception. System.InvalidOperationException: Shop is closed.";
        const string Second = "Initialization method Synthetic.Web.OrderTests.Init threw exception. System.InvalidOperationException: Shop is closed.";
        string key = Form(First, Frame).Key;
        Assert.Equal(key, Form(Second, Frame).Key);
        Assert.Equal(key, Form("Test method Synthetic.Web.CartTests.Add threw exception: \r\nSystem.InvalidOperationException: Shop is closed", Frame).Key);
        Assert.Equal(Form(First, Frame).Layout, Form("System.InvalidOperationException: Shop is closed", Frame).Layout);
        const string Unidentified = "Initialization method Synthetic.Web.OrderTests.Init threw exception. System.NullReferenceException: Object reference not set to an instance of an object..";
        ErrorSignature here = Form(Unidentified, Frame);
        Assert.Equal("D|system.nullreferenceexception|object reference not set to an instance of an object.|@" + Frame, here.Key);
        Assert.NotEqual(here.Key, Form(Unidentified, "Synthetic.Web.Pages.LoginPage.Open").Key);
    }

    // MSTest closes the text it wraps with one period, after the message's last line: it is dropped
    // only when the whole message was read, since otherwise the last line read is not the message's.
    [Fact]
    public void MSTestsClosingPeriodIsDroppedWhenTheWholeMessageWasRead()
    {
        const string OneLine = "Initialization method Synthetic.Web.CartTests.Init threw exception. Synthetic.Web.CartException: Cart is empty.";
        Assert.Equal(Form("Synthetic.Web.CartException: Cart is empty").Key, ErrorForms.Read(ErrorText.ScannedLines(OneLine), Frame, []).Form.Key);
        Assert.Equal(Form("Synthetic.Web.CartException: Cart is empty.").Key, ErrorForms.Read(ErrorText.ScannedLines(OneLine), Frame, [], whole: false).Form.Key);
        Assert.Equal("Synthetic.Web.CartException: Cart is empty · Initialization method Synthetic.Web.CartTests.Init threw exception.", Form(OneLine).Line);
        // A message's own last period, before MSTest's, stays.
        Assert.Equal(Form("Synthetic.Web.CartException: Cart is empty.").Key, Form(OneLine.Replace("empty.", "empty..", StringComparison.Ordinal)).Key);
        // On the last line of a message of several, here the call log's target.
        const string Lines = "Initialization method Synthetic.Web.CartTests.Init threw exception. System.TimeoutException: Timeout 30000ms exceeded.\r\nCall log:\r\n  - waiting for Locator(\"#username\").";
        string unwrapped = Form("System.TimeoutException: Timeout 30000ms exceeded.\r\nCall log:\r\n  - waiting for Locator(\"#username\")", Frame).Key;
        Assert.Equal(unwrapped, ErrorForms.Read(ErrorText.ScannedLines(Lines), Frame, []).Form.Key);
        Assert.NotEqual(unwrapped, ErrorForms.Read(ErrorText.ScannedLines(Lines), Frame, [], whole: false).Form.Key);
        Assert.True(ErrorText.ReadsWhole(Lines));
        Assert.False(ErrorText.ReadsWhole(string.Concat(Enumerable.Repeat("line\r\n", ErrorText.MaximumScannedLines)) + "more"));
        Assert.True(ErrorText.ReadsWhole(string.Concat(Enumerable.Repeat("line\r\n", ErrorText.MaximumScannedLines)) + " \r\n"));
    }

    // M7: a default message of the runtime says nothing the type does not, so the form is the type at
    // its frame; a message the test wrote stays part of the form.
    [Fact]
    public void ADefaultMessageIsTheTypeAtItsFrame()
    {
        ErrorSignature form = Form("System.NullReferenceException: Object reference not set to an instance of an object.", Frame);
        Assert.Equal("D|system.nullreferenceexception|object reference not set to an instance of an object.|@" + Frame, form.Key);
        Assert.Equal(form.Key, Form("System.NullReferenceException: Object reference not set to an instance of an object.", Frame).Key);
        Assert.StartsWith("X|", Form("System.NullReferenceException: Cart is null", Frame).Key, StringComparison.Ordinal);
    }

    // The default texts of CoreLib and System.Linq, in .NET 10 and .NET Framework 4.8, say nothing the
    // type and the frame do not: two tests that throw one of them at two places are two errors, and at
    // one place one error. A type has several, so its text is part of the key.
    [Theory]
    [InlineData("System.InvalidOperationException: Sequence contains no elements")]
    [InlineData("System.InvalidOperationException: Sequence contains no matching element")]
    [InlineData("System.InvalidOperationException : Sequence contains more than one element")]
    [InlineData("System.InvalidOperationException: Sequence contains more than one matching element")]
    [InlineData("System.InvalidOperationException: Collection was modified; enumeration operation may not execute.")]
    [InlineData("System.InvalidOperationException: Nullable object must have a value.")]
    [InlineData("System.InvalidOperationException: Operation is not valid due to the current state of the object.")]
    [InlineData("System.Collections.Generic.KeyNotFoundException: The given key was not present in the dictionary.")]
    [InlineData("System.TimeoutException: The operation has timed out.")]
    [InlineData("System.InvalidCastException: Specified cast is not valid.")]
    [InlineData("System.ObjectDisposedException: Cannot access a disposed object.\r\nObject name: 'System.Net.Http.HttpClient'.")]
    [InlineData("System.FormatException: Input string was not in a correct format.")]
    [InlineData("Test method Synthetic.Web.CartTests.First threw exception: \r\nSystem.InvalidOperationException: Sequence contains no elements")]
    public void EachDefaultTextIsTheTypeAtItsFrame(string message)
    {
        ErrorSignature here = Form(message, Frame);
        Assert.True(here.IsLocated);
        Assert.StartsWith("D|", here.Key, StringComparison.Ordinal);
        Assert.NotEqual(here.Key, Form(message, "Synthetic.Web.Pages.LoginPage.Open").Key);
        // A custom message of the same type stays part of the form.
        Assert.StartsWith("X|", Form(message.Split('\n')[^1].Split(':')[0] + ": Cart 4711 is empty", Frame).Key, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoDefaultTextsOfOneTypeAtOnePlaceAreTwoErrors() =>
        Assert.NotEqual(Form("System.InvalidOperationException: Sequence contains no elements", Frame).Key,
            Form("System.InvalidOperationException: Sequence contains more than one element", Frame).Key);

    // M10 and M11: a built-in rule makes one generic error of its texts, and reads an inner exception.
    [Theory]
    [InlineData("System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it. (selenium.example.test:4444)", "ConnectionRefused")]
    [InlineData("OpenQA.Selenium.WebDriverException: unknown error: net::ERR_CONNECTION_REFUSED", "ConnectionRefused")]
    [InlineData("OpenQA.Selenium.WebDriverException: Unexpected error.\r\n ---> System.Net.WebException: Unable to connect to the remote server\r\n ---> System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it selenium.example.test:4444", "ConnectionRefused")]
    [InlineData("System.Net.Http.HttpRequestException: No such host is known. (shop.example.test:443)", "NameResolution")]
    [InlineData("System.Net.Http.HttpRequestException: Response status code does not indicate success: 503 (Service Unavailable).", "ServerUnavailable")]
    [InlineData("System.Net.WebException: The remote server returned an error: (503) Server Unavailable.", "ServerUnavailable")]
    [InlineData("System.Net.WebException: Le serveur distant a retourné une erreur : (502) Passerelle incorrecte.", "ServerUnavailable")]
    [InlineData("OpenQA.Selenium.WebDriverException: session not created: This version of the driver supports browser version 120", "WebDriverSession")]
    [InlineData("OpenQA.Selenium.WebDriverException: The HTTP request to the remote WebDriver server for URL http://selenium.example.test:4444/session timed out after 60 seconds.", "WebDriverSession")]
    [InlineData("OpenQA.Selenium.WebDriverTimeoutException: timeout: Timed out receiving message from renderer: 29.645", "PageLoadTimeout")]
    [InlineData(Timeout1412, "PlaywrightTimeout")]
    [InlineData(Timeout1630, "PlaywrightTimeout")]
    [InlineData("Test method Synthetic.Shop.CheckoutTests.PlaceOrder threw exception: \r\nSystem.TimeoutException: Timeout 15000ms exceeded.", "PlaywrightTimeout")]
    // Selenium.WebDriver 4.50.0: a request to the driver that failed is the driver's, whatever its cause.
    [InlineData("OpenQA.Selenium.WebDriverException: An unknown exception was encountered sending an HTTP request to the remote WebDriver server for URL http://localhost:51234/session/2f1c9a7e/url. The exception message was: No connection could be made because the target machine actively refused it. (localhost:51234)", "WebDriverSession")]
    [InlineData("OpenQA.Selenium.WebDriverException: Driver service process exited unexpectedly before initialization completed. Service URL: http://localhost:51234/", "WebDriverSession")]
    // Winsock 10060 in English; System.Net.Http of .NET 10; System.dll of .NET Framework 4.8 with WebException; Chromium.
    [InlineData("System.Net.Http.HttpRequestException: A connection attempt failed because the connected party did not properly respond after a period of time, or established connection failed because connected host has failed to respond. (shop.example.test:443)", "NetworkTimeout")]
    [InlineData("System.Threading.Tasks.TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.", "NetworkTimeout")]
    [InlineData("System.Net.WebException: The operation has timed out", "NetworkTimeout")]
    [InlineData("System.Net.Http.HttpRequestException : An error occurred while sending the request.\r\n  ----> System.Net.WebException : The operation has timed out.", "NetworkTimeout")]
    [InlineData("OpenQA.Selenium.WebDriverException: unknown error: net::ERR_CONNECTION_TIMED_OUT", "NetworkTimeout")]
    [InlineData("Microsoft.Playwright.PlaywrightException : net::ERR_TIMED_OUT at https://shop.example.test/cart", "NetworkTimeout")]
    // Winsock 10054 and 10053 in English; .NET Framework 4.8 and .NET 10; Chromium.
    [InlineData("System.Net.Http.HttpRequestException: An error occurred while sending the request. ---> System.Net.Sockets.SocketException: An existing connection was forcibly closed by the remote host", "ConnectionReset")]
    [InlineData("System.IO.IOException: An established connection was aborted by the software in your host machine.", "ConnectionReset")]
    [InlineData("System.Net.WebException : The underlying connection was closed: An unexpected error occurred on a receive.", "ConnectionReset")]
    [InlineData("System.Net.Http.HttpRequestException: The response ended prematurely.", "ConnectionReset")]
    [InlineData("OpenQA.Selenium.WebDriverException: unknown error: net::ERR_CONNECTION_RESET", "ConnectionReset")]
    [InlineData("Microsoft.Playwright.PlaywrightException : net::ERR_CONNECTION_CLOSED at https://shop.example.test/", "ConnectionReset")]
    [InlineData("Microsoft.Playwright.PlaywrightException : net::ERR_EMPTY_RESPONSE at https://shop.example.test/", "ConnectionReset")]
    // .NET 10 and .NET Framework 4.8, the second after "The underlying connection was closed:"; Chromium.
    [InlineData("System.Net.Http.HttpRequestException: The SSL connection could not be established, see inner exception.", "TlsFailure")]
    [InlineData("System.Net.WebException: The underlying connection was closed: Could not establish trust relationship for the SSL/TLS secure channel.", "TlsFailure")]
    [InlineData("System.Net.WebException: The request was aborted: Could not create SSL/TLS secure channel.", "TlsFailure")]
    [InlineData("OpenQA.Selenium.WebDriverException: unknown error: net::ERR_SSL_PROTOCOL_ERROR", "TlsFailure")]
    [InlineData("Microsoft.Playwright.PlaywrightException : net::ERR_CERT_AUTHORITY_INVALID at https://shop.example.test/", "TlsFailure")]
    // Microsoft.Data.SqlClient 7.1.2 and System.Data of .NET Framework 4.8, in English and in SqlClient's French.
    [InlineData("Microsoft.Data.SqlClient.SqlException: A network-related or instance-specific error occurred while establishing a connection to SQL Server. The server was not found or was not accessible. (provider: TCP Provider, error: 0 - A connection attempt failed because the connected party did not properly respond after a period of time, or established connection failed because connected host has failed to respond.)", "DatabaseUnavailable")]
    [InlineData("Microsoft.Data.SqlClient.SqlException: Connection Timeout Expired.  The timeout period elapsed while attempting to consume the pre-login handshake acknowledgement.", "DatabaseUnavailable")]
    [InlineData("System.InvalidOperationException: Timeout expired.  The timeout period elapsed prior to obtaining a connection from the pool.  This may have occurred because all pooled connections were in use and max pool size was reached.", "DatabaseUnavailable")]
    [InlineData("System.Data.SqlClient.SqlException: A transport-level error has occurred when receiving results from the server. (provider: TCP Provider, error: 0 - An existing connection was forcibly closed by the remote host.)", "DatabaseUnavailable")]
    [InlineData("System.Data.SqlClient.SqlException: A transport-level error has occured during SSPI handshake.", "DatabaseUnavailable")]
    [InlineData("Microsoft.Data.SqlClient.SqlException : Une erreur liée au réseau ou spécifique à l'instance s'est produite lors de l'établissement d'une connexion à SQL Server. Le serveur est introuvable ou n'est pas accessible.", "DatabaseUnavailable")]
    [InlineData("Microsoft.Data.SqlClient.SqlException : Le délai d'attente pour la connexion expiré. Le délai d'attente s'est écoulé au début de la phase de préconnexion.", "DatabaseUnavailable")]
    [InlineData("System.InvalidOperationException : Expiration du délai d'attente. Le délai d'attente s'est écoulé avant obtention d'une connexion du pool.", "DatabaseUnavailable")]
    [InlineData("Microsoft.Data.SqlClient.SqlException : Une erreur de niveau transport s'est produite lors de la réception des résultats du serveur.", "DatabaseUnavailable")]
    public void ABuiltInRuleMakesOneGenericErrorOfItsTexts(string message, string rule)
    {
        ErrorSignature form = Form(message, Frame, BuiltInErrorRules.All);
        Assert.Equal(rule, form.Rule?.BuiltInId);
        Assert.True(form.Rule!.IsGeneric);
        Assert.Equal("R|b:" + rule, form.Key);
    }

    // A rule reads each inner exception, with and without its type, in the form each framework and
    // runtime writes it.
    [Theory]
    // MSTest's text, and Exception.ToString in .NET Framework 4.8: inside the line.
    [InlineData("System.Net.Http.HttpRequestException: An error occurred while sending the request. ---> System.Net.WebException: Unable to reach the proxy ---> System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it 10.0.0.5:443")]
    // Exception.ToString in .NET 10.
    [InlineData("System.Net.Http.HttpRequestException: An error occurred while sending the request.\r\n ---> System.Net.WebException: Unable to reach the proxy\r\n ---> System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it.")]
    // NUnit 3.14.0 and 4.6.1.
    [InlineData("System.Net.Http.HttpRequestException : An error occurred while sending the request.\r\n  ----> System.Net.Sockets.SocketException : No connection could be made because the target machine actively refused it")]
    // xunit.v3.common 4.0.1, one level deeper.
    [InlineData("System.Net.Http.HttpRequestException : An error occurred while sending the request.\r\n---- System.Net.WebException : Unable to reach the proxy\r\n-------- System.Net.Sockets.SocketException : No connection could be made because the target machine actively refused it")]
    // MSTest's text of a container in a container, every inner exception on one line.
    [InlineData("Test method Synthetic.Web.ApiTests.Get threw exception: \r\nSystem.AggregateException: One or more errors occurred. ---> System.Net.Http.HttpRequestException: An error occurred while sending the request. ---> System.Net.WebException: Unable to reach the proxy ---> System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it")]
    public void ARuleReadsEachInnerException(string message)
    {
        ErrorRule refused = new("Refused", ["No connection could be made because the target machine actively refused it*"], true);
        ErrorRule proxy = new("Proxy", ["System.Net.WebException*: Unable to reach the proxy"], true);
        Assert.Same(refused, Form(message, Frame, [refused]).Rule);
        if (message.Contains("proxy", StringComparison.Ordinal)) Assert.Same(proxy, Form(message, Frame, [proxy]).Rule);
        // So does a rule on the text that holds the inner exceptions, as on the line before.
        ErrorRule holder = new("Request failed", ["*An error occurred while sending the request.*"], true);
        Assert.Same(holder, Form(message, Frame, [holder]).Rule);
        // The type a heading shows is the innermost one, in every form.
        Assert.Equal("System.Net.Sockets.SocketException", ErrorText.ExceptionType(new AdoTestAttempt
        {
            Number = 1, RunId = 1, ResultId = 1, Outcome = "Failed", OutcomeClass = AdoTestOutcomeClass.Failure, ErrorMessage = message,
        }));
        // A line of dashes that is no inner exception, such as a string difference's caret, is not read as one.
        Assert.Equal(0, ErrorText.InnerMark("-----------^"));
        Assert.Equal(0, ErrorText.InnerMark("--- End of inner exception stack trace ---"));
    }

    // An error that only says it holds others is read by the first error it holds, which shows first,
    // with the container's text after it; a container in a container too.
    [Theory]
    // NUnit 3.14.0 and 4.6.1.
    [InlineData("System.AggregateException : One or more errors occurred.\r\n  ----> System.InvalidOperationException : Cart is empty",
        "System.InvalidOperationException : Cart is empty", "System.AggregateException : One or more errors occurred.")]
    // xunit.v3.common 4.0.1.
    [InlineData("System.Reflection.TargetInvocationException : Exception has been thrown by the target of an invocation.\r\n---- System.InvalidOperationException : Price list is not loaded",
        "System.InvalidOperationException : Price list is not loaded", "System.Reflection.TargetInvocationException : Exception has been thrown by the target of an invocation.")]
    // Exception.ToString in .NET 10.
    [InlineData("System.Net.Http.HttpRequestException: An error occurred while sending the request.\r\n ---> System.IO.IOException: Unable to read the response\r\n   --- End of inner exception stack trace ---",
        "System.IO.IOException: Unable to read the response", "System.Net.Http.HttpRequestException: An error occurred while sending the request.")]
    // MSTest's text: inside the line, the first inner exception without those it holds.
    [InlineData("Test method Synthetic.Web.ApiTests.Get threw exception: \r\nSystem.Net.Http.HttpRequestException: An error occurred while sending the request. ---> System.IO.IOException: Unable to read the response ---> System.Net.Sockets.SocketException: Busy",
        "System.IO.IOException: Unable to read the response", "System.Net.Http.HttpRequestException: An error occurred while sending the request.")]
    // A container in a container, on lines of their own and on one line.
    [InlineData("System.Reflection.TargetInvocationException : Exception has been thrown by the target of an invocation.\r\n---- System.AggregateException : One or more errors occurred.\r\n-------- System.InvalidOperationException : Cart is empty",
        "System.InvalidOperationException : Cart is empty", "System.AggregateException : One or more errors occurred. · System.Reflection.TargetInvocationException : Exception has been thrown by the target of an invocation.")]
    [InlineData("Test method Synthetic.Web.ApiTests.Get threw exception: \r\nSystem.AggregateException: One or more errors occurred. ---> System.Net.Http.HttpRequestException: An error occurred while sending the request. ---> System.IO.IOException: Unable to read the response ---> System.Net.Sockets.SocketException: Busy",
        "System.IO.IOException: Unable to read the response", "System.Net.Http.HttpRequestException: An error occurred while sending the request. · System.AggregateException: One or more errors occurred.")]
    // NUnit's list of the failures of Assert.Multiple, read up to the next entry; xUnit's Assert.Multiple.
    [InlineData("Multiple failures or warnings in test:\r\n  1) Cart total is wrong\r\n  2) Cart count is wrong", "Cart total is wrong", "Multiple failures or warnings in test:")]
    [InlineData("Assert.Multiple() Failure: Multiple failures were encountered\r\n---- Assert.Equal() Failure: Values differ\r\nExpected: 25\r\nActual:   20",
        "Assert.Equal() Failure: Values differ · Expected: 25 · Actual:   20", "Assert.Multiple() Failure: Multiple failures were encountered")]
    public void AContainerIsReadByTheFirstErrorItHolds(string message, string error, string container)
    {
        ErrorSignature form = Form(message, Frame);
        Assert.Equal(error + " · " + container, form.Line);
        Assert.NotEqual(form.Key, Form(message.Replace("Cart", "Basket", StringComparison.Ordinal).Replace("list", "table", StringComparison.Ordinal)
            .Replace("response", "request", StringComparison.Ordinal).Replace("25", "Twenty-five", StringComparison.Ordinal), Frame).Key);
    }

    // MSTest's AreEqual with a value of several lines: the whole expected value identifies, with the
    // test author's message after the actual value; the actual value only varies.
    [Fact]
    public void AnAreEqualOfSeveralLinesIsKeyedOnItsWholeExpectedValue()
    {
        static string Json(string state, string actual, string message = "") =>
            "Assert.AreEqual failed. Expected:<{\r\n  \"id\": 1,\r\n  \"state\": \"" + state + "\"\r\n}>. Actual:<{\r\n  \"id\": 1,\r\n  \"state\": \"" + actual + "\"\r\n}>. " + message;
        ErrorSignature paid = Form(Json("paid", "open"), Frame);
        Assert.Equal("MsTestAreEqual", paid.TemplateId);
        Assert.False(paid.IsLocated);
        Assert.Equal(paid.Key, Form(Json("paid", "void"), Frame).Key);
        Assert.NotEqual(paid.Key, Form(Json("shipped", "open"), Frame).Key);
        Assert.NotEqual(paid.Key, Form(Json("paid", "open", "Order body"), Frame).Key);
        Assert.Equal(Form(Json("paid", "open", "Order body"), Frame).Key, Form(Json("paid", "void", "Order body"), Frame).Key);
        // Only the actual value spans lines: it is left out.
        ErrorSignature busy = Form("Assert.AreEqual failed. Expected:<OK>. Actual:<Service busy\r\nretry later>. ", Frame);
        Assert.Equal(busy.Key, Form("Assert.AreEqual failed. Expected:<OK>. Actual:<Gateway error\r\nupstream closed>. ", Frame).Key);
        Assert.Equal(busy.Key, Form("Assert.AreEqual failed. Expected:<OK>. Actual:<Error>. ", Frame).Key);
        // The French form of MSTest 3.11.1.
        Assert.Equal(busy.Key, Form("Échec de Assert.AreEqual. Attendu : <OK>, Réel : <Service occupé\r\nréessayer>. ", Frame).Key);
        Assert.Equal(paid.Key, Form(Json("paid", "open").Replace("Assert.AreEqual failed. Expected:<", "Échec de Assert.AreEqual. Attendu : <", StringComparison.Ordinal)
            .Replace(">. Actual:<", ">, Réel : <", StringComparison.Ordinal), Frame).Key);
        // An expected value whose end is out of reach is not known: the form is located.
        string far = "Assert.AreEqual failed. Expected:<{\r\n" + string.Concat(Enumerable.Range(1, 12).Select(static line => "  \"line" + line.ToString(CultureInfo.InvariantCulture) + "\": 0,\r\n"))
            + "}>. Actual:<{}>. ";
        ErrorSignature located = Form(far, Frame);
        Assert.True(located.IsLocated);
        Assert.NotEqual(located.Key, Form(far, "Synthetic.Web.Pages.LoginPage.Open").Key);
    }

    // The entries of NUnit's list are read one at a time, and a container whose first error is out of
    // reach, or absent, is read as any other text.
    [Fact]
    public void AContainerWithoutAnErrorInReachIsReadAsItIs()
    {
        Assert.Equal(Form("Cart total is wrong\r\nExpected: 25\r\nBut was:  20").Key,
            Form("Multiple failures or warnings in test:\r\n  1) Cart total is wrong\r\n  Expected: 25\r\n  But was:  20\r\n  2) Cart count is wrong\r\n  Expected: 3\r\n  But was:  2").Key);
        Assert.Equal("X|system.aggregateexception: one or more errors occurred.", Form("System.AggregateException : One or more errors occurred.").Key);
        string far = "System.AggregateException : One or more errors occurred.\r\n" + string.Concat(Enumerable.Range(1, 11).Select(static line => "detail " + line.ToString(CultureInfo.InvariantCulture) + "\r\n"))
            + "  ----> System.InvalidOperationException : Cart is empty";
        Assert.Equal("X|system.aggregateexception: one or more errors occurred.", Form(far).Key);
    }

    // A configured rule is also tried on the call-log entry that names what a Playwright call waited
    // for, so it can take one locator out of Playwright timeout.
    [Fact]
    public void AConfiguredRuleCanNameOneLocatorOfPlaywrightsTimeout()
    {
        ErrorRule submit = new("Submit button missing", ["waiting for Locator(\"#submit\")"], false);
        IReadOnlyList<ErrorRule> rules = [submit, .. BuiltInErrorRules.All];
        Assert.Same(submit, Form(Timeout1630.Replace("#place-order", "#submit", StringComparison.Ordinal), Frame, rules).Rule);
        Assert.Equal("PlaywrightTimeout", Form(Timeout1630, Frame, rules).Rule!.BuiltInId);
        ErrorRule status = new("Status not shown", ["waiting for Locator(\"#status\")"], false);
        Assert.Same(status, Form(Expect1630, Frame, [status]).Rule);
    }

    [Theory]
    // The status code alone, or in a test's own text, is no server error.
    [InlineData("Assert.AreEqual failed. Expected:<503>. Actual:<200>. ")]
    [InlineData("Expected 503 items (503) in the cart")]
    [InlineData("OpenQA.Selenium.WebDriverTimeoutException: Timed out after 30 seconds")]
    // A wait for an event that never came says something about the test, and so does an assertion.
    [InlineData("System.TimeoutException : Timeout 30000ms exceeded while waiting for event \"download\"")]
    [InlineData(Expect1630)]
    // A timeout that no WebException names is the default text of any TimeoutException; a slow query
    // and a deadlock say something about the product.
    [InlineData("System.TimeoutException: The operation has timed out.")]
    [InlineData("Microsoft.Data.SqlClient.SqlException: Execution Timeout Expired.  The timeout period elapsed prior to completion of the operation or the server is not responding.")]
    [InlineData("Microsoft.Data.SqlClient.SqlException: Transaction (Process ID 61) was deadlocked on lock resources with another process and has been chosen as the deadlock victim. Rerun the transaction.")]
    public void ABuiltInRuleLeavesOtherTextsAlone(string message) => Assert.Null(Form(message, Frame, BuiltInErrorRules.All).Rule);

    // The driver comes first, then the database, TLS before a closed connection, and every built-in
    // rule has a name in both catalogs.
    [Fact]
    public void TheBuiltInRulesComeInTheirOrderWithTheirNames()
    {
        Assert.Equal(["WebDriverSession", "DatabaseUnavailable", "TlsFailure", "NetworkTimeout", "NetworkTimeout", "ConnectionReset", "ConnectionRefused",
            "NameResolution", "ServerUnavailable", "PageLoadTimeout", "PlaywrightTimeout"], BuiltInErrorRules.All.Select(static rule => rule.BuiltInId));
        Assert.All(BuiltInErrorRules.All, static rule => Assert.True(rule.IsGeneric));
        foreach (string id in BuiltInErrorRules.All.Select(static rule => rule.BuiltInId!).Distinct(StringComparer.Ordinal))
        {
            AdoMessage name = Enum.Parse<AdoMessage>("TestReportRule" + id);
            Assert.NotEqual(Messages.Get(name, CultureInfo.GetCultureInfo("en-US")), Messages.Get(name, CultureInfo.GetCultureInfo("fr-CA")));
        }
    }

    // Playwright's action timeout is one generic error that keeps each message's parts, so its group
    // can show what each test waited for; a configured rule comes first and can keep it specific.
    [Fact]
    public void AConfiguredRuleCanKeepPlaywrightsTimeoutSpecific()
    {
        ErrorSignature generic = Form(Timeout1630, Frame, BuiltInErrorRules.AfterConfigured([]));
        Assert.Equal("PlaywrightTimeout", generic.Rule!.BuiltInId);
        Assert.True(generic.Rule.IsGeneric);
        Assert.Equal(Form(Timeout1630).Line, generic.Line);
        Assert.Equal("T|Playwright.Timeout", generic.Layout);
        ErrorSignature specific = Form(Timeout1630, Frame,
            BuiltInErrorRules.AfterConfigured([new ErrorRuleOptions { Name = "Slow checkout", Patterns = ["Timeout *ms exceeded."], Generic = false }]));
        Assert.Equal("Slow checkout", specific.Rule!.Name);
        Assert.Null(specific.Rule.BuiltInId);
        Assert.False(specific.Rule.IsGeneric);
        Assert.Contains(specific.Parts, static part => part.Text == "Locator(\"#place-order\")" && part.Slot == 6);
    }

    // M2: a configured rule joins its texts in every language, comes before the built-in rules, and
    // keeps the text as the server sent it.
    [Fact]
    public void AConfiguredRuleJoinsItsTextsAndComesFirst()
    {
        ErrorRule rule = new("Home page did not load", ["Home page did not load within * seconds", "La page d'accueil ne s'est pas chargée en moins de * secondes"], true);
        IReadOnlyList<ErrorRule> rules = [rule, .. BuiltInErrorRules.All];
        ErrorSignature english = Form("Synthetic.Web.HomePageException: Home page did not load within 30 seconds", Frame, rules);
        ErrorSignature french = Form("Synthetic.Web.HomePageException: La page d’accueil ne s’est pas chargée en moins de 30 secondes", Frame, rules);
        Assert.Same(rule, english.Rule);
        Assert.Equal(english.Key, french.Key);
        Assert.Equal("Synthetic.Web.HomePageException: La page d’accueil ne s’est pas chargée en moins de 30 secondes", french.Line);
        // A report applies the configured rules in file order, then the built-in ones.
        ErrorSignature first = Form("System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it.", Frame,
            BuiltInErrorRules.AfterConfigured([new ErrorRuleOptions { Name = "Refused on purpose", Patterns = ["*actively refused*"], Generic = false }]));
        Assert.Equal("Refused on purpose", first.Rule!.Name);
        Assert.Null(first.Rule.BuiltInId);
        Assert.False(first.Rule.IsGeneric);
        Assert.Equal("ConnectionRefused", Form("System.Net.Sockets.SocketException: No connection could be made because the target machine actively refused it.",
            Frame, BuiltInErrorRules.AfterConfigured([])).Rule!.BuiltInId);
    }

    // The parts of a form are the server's text, cut into slots: joined, they give the line back.
    [Theory]
    [InlineData("Échec de Assert.AreEqual. Attendu : <Bienvenue>, Réel : <Erreur>. Titre de la page")]
    [InlineData("System.TimeoutException: Timed out after 3000 ms waiting for #submit")]
    [InlineData("Le test « SubmitOrder » a expiré après 5000 ms")]
    public void ThePartsOfAOneLineFormAreTheLineAsSent(string message) => Assert.Equal(message.TrimEnd(), Form(message).Line);

    [Fact]
    public void AFormOfSeveralLinesShowsItsIdentifyingLines()
    {
        ErrorSignature form = Form("Échec de Assert.AreEqual. La longueur de chaîne attendue 9 mais était 5.\r\nAttendu :       \"Bienvenue\"\r\nMais c'était :  \"Error\"\r\n-----------------^");
        Assert.Equal("Échec de Assert.AreEqual. La longueur de chaîne attendue 9 mais était 5. · Attendu :       \"Bienvenue\" · Mais c'était :  \"Error\"", form.Line);
        Assert.Contains(form.Parts, static part => part.Text == "\"Bienvenue\"" && part.Slot == 0);
        Assert.Contains(form.Parts, static part => part.Text == "\"Error\"" && part.Slot == 1);
    }

    // A Playwright timeout is keyed on what the call log says it waited for, whatever the retries and
    // whichever version wrote the log; its target is a slot of its own.
    [Fact]
    public void APlaywrightTimeoutIsKeyedOnWhatItWaitedFor()
    {
        ErrorSignature older = Form(Timeout1412, Frame), newer = Form(Timeout1630, Frame);
        Assert.Equal(older.Key, newer.Key);
        Assert.Equal(older.Layout, newer.Layout);
        Assert.False(newer.IsLocated);
        Assert.Contains(newer.Parts, static part => part.Text == "Locator(\"#place-order\")" && part.Slot == 6);
        Assert.Contains(newer.Parts, static part => part.Text == "30000" && part.Slot >= 0);
        Assert.Equal(newer.Key, Form(Timeout1630.Replace("30000", "45000", StringComparison.Ordinal), Frame).Key);
        // Another element, a navigation or an event is another error.
        Assert.NotEqual(newer.Key, Form(Timeout1630.Replace("#place-order", "#cancel-order", StringComparison.Ordinal), Frame).Key);
        ErrorSignature navigation = Form("System.TimeoutException : Timeout 30000ms exceeded.\r\nCall log:\r\n  - navigating to \"https://shop.example.test/checkout\", waiting until \"load\"", Frame);
        Assert.Equal("System.TimeoutException : Timeout 30000ms exceeded. · navigating to \"https://shop.example.test/checkout\", waiting until \"load\"", navigation.Line);
        Assert.NotEqual(newer.Key, navigation.Key);
        ErrorSignature download = Form("System.TimeoutException : Timeout 30000ms exceeded while waiting for event \"download\"", Frame);
        Assert.False(download.IsLocated);
        Assert.NotEqual(download.Key, Form("System.TimeoutException : Timeout 30000ms exceeded while waiting for event \"popup\"", Frame).Key);
    }

    // A Playwright assertion is keyed on its kind, its expected value, the test's own message and its
    // locator; the actual value and the driver's message only vary.
    [Fact]
    public void APlaywrightAssertionIsKeyedOnWhatItExpects()
    {
        ErrorSignature older = Form(Expect1412, Frame), newer = Form(Expect1630, Frame);
        Assert.False(older.IsLocated);
        Assert.Equal(older.Key, Form(Expect1412.Replace("'Payment declined'", "'Card expired'", StringComparison.Ordinal), Frame).Key);
        Assert.Equal(newer.Key, Form(Expect1630.Replace("Error: element(s) not found", "Error: strict mode violation", StringComparison.Ordinal), Frame).Key);
        Assert.Contains(older.Parts, static part => part.Text == "Order placed" && part.Slot == 0);
        Assert.Contains(older.Parts, static part => part.Text == "Payment declined" && part.Slot == 1);
        Assert.Contains(newer.Parts, static part => part.Text == "Order placed" && part.Slot == 0);
        Assert.Contains(newer.Parts, static part => part.Text == "element(s) not found" && part.Slot == 3);
        Assert.Contains(newer.Parts, static part => part.Text == "Locator(\"#status\")" && part.Slot == 6);
        // The expected value that the driver's message carries tells two assertions apart.
        Assert.NotEqual(newer.Key, Form(Expect1630.Replace("'Order placed'", "'Order shipped'", StringComparison.Ordinal), Frame).Key);
        Assert.NotEqual(older.Key, Form(Expect1412.Replace("'Order placed'", "'Order shipped'", StringComparison.Ordinal), Frame).Key);
        // So do another locator and a negated assertion.
        Assert.NotEqual(older.Key, Form(Expect1412.Replace("#status", "#banner", StringComparison.Ordinal), Frame).Key);
        const string Visible = "Microsoft.Playwright.PlaywrightException : Locator expected to be visible \r\nCall log:\r\n  - LocatorAssertions.ToBeVisibleAsync with timeout 5000ms\r\n  - waiting for Locator(\"#cart\")";
        ErrorSignature negated = Form(Visible.Replace("expected to", "expected not to", StringComparison.Ordinal), Frame);
        Assert.Equal("Playwright.Expect", negated.TemplateId);
        Assert.NotEqual(Form(Visible, Frame).Key, negated.Key);
        // An attribute's name belongs to the assertion, its value is the expected one.
        ErrorSignature attribute = Form("Microsoft.Playwright.PlaywrightException : Locator expected to have attribute 'data-state' 'open'\r\nBut was: 'closed' ", Frame);
        Assert.Contains(attribute.Parts, static part => part.Text == "open" && part.Slot == 0);
        Assert.StartsWith("Microsoft.Playwright.PlaywrightException : Locator expected to have attribute 'data-state' '", attribute.Line, StringComparison.Ordinal);
    }

    // The test's own message comes first, on one line or on several; it identifies the assertion.
    [Fact]
    public void ThePlaywrightTestsOwnMessageIdentifiesTheAssertion()
    {
        const string Head = "Locator expected to have text '1'\r\nBut was: '0' \r\nCall log:\r\n  - Expect \"ToHaveTextAsync\" with timeout 5000ms\r\n  - waiting for Locator(\"#cart-badge\")";
        ErrorSignature bare = Form("Microsoft.Playwright.PlaywrightException : " + Head, Frame);
        ErrorSignature one = Form("Microsoft.Playwright.PlaywrightException : Cart badge after adding an item\r\n\r\n" + Head, Frame);
        ErrorSignature two = Form("Microsoft.Playwright.PlaywrightException : Cart badge after adding an item\r\nshould count it\r\n\r\n" + Head, Frame);
        // A message that reads like an assertion is still the test's own: the last one before the call log is the head.
        ErrorSignature alike = Form("Microsoft.Playwright.PlaywrightException : Page expected to show the cart\r\n\r\n" + Head, Frame);
        Assert.All([bare, one, two, alike], static form => Assert.Equal("Playwright.Expect", form.TemplateId));
        Assert.Equal(4, new[] { bare.Key, one.Key, two.Key, alike.Key }.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("Microsoft.Playwright.PlaywrightException : Page expected to show the cart · Locator expected to have text '1' · waiting for Locator(\"#cart-badge\") · But was: '0'",
            alike.Line);
        Assert.Equal("System.TimeoutException", Form(Timeout1630).PrefixType);
        Assert.Equal("Microsoft.Playwright.PlaywrightException", one.PrefixType);
    }

    // Only a PlaywrightException is read as a Playwright assertion: a test author's message that starts
    // like one stays the framework's, with its expected and actual values.
    [Theory]
    [InlineData("  Page expected to show the cart badge\r\n  Expected: True\r\n  But was:  False\r\n", "NUnit.Constraint")]
    [InlineData("Page expected to show the cart badge\r\nExpected: True\r\nActual:   False", null)]
    [InlineData("Synthetic.Store.CartException: Locator expected to have text 'Cart'", null)]
    public void OnlyAPlaywrightExceptionIsReadAsAPlaywrightAssertion(string message, string? template) => Assert.Equal(template, Form(message, Frame).TemplateId);

    // An expected value that the error line carries keeps every character as sent, a combining mark
    // at its end included.
    [Fact]
    public void AnExpectedValueOnTheErrorLineKeepsItsCombiningMarks()
    {
        ErrorSignature form = Form(Expect1630.Replace("Order placed", "Café", StringComparison.Ordinal));
        Assert.Contains(form.Parts, static part => part.Text == "Café" && part.Slot == 0);
        Assert.StartsWith("Microsoft.Playwright.PlaywrightException : Locator expected to have text 'Café' · ", form.Line, StringComparison.Ordinal);
    }

    // A page's URL is keyed by its path: the host changes between environments, and a segment that is
    // a number or an ID is a value, but a name with a digit is not.
    [Theory]
    [InlineData("https://shop.example.test/orders/1234", "https://shop-staging.example.test/orders/1235?tab=items", true)]
    [InlineData("https://shop.example.test/orders/1234", "/orders/1234/", true)]
    [InlineData("https://shop.example.test/orders/3f2504e0-4f89-11d3-9a0c-0305e82c3301", "https://shop.example.test/orders/0b2c5e71-1d3a-4c9f-8e8a-6b2f0c7d9e11", true)]
    [InlineData("https://login.example.test/oauth2/callback", "https://login.example.test/saml2/callback", false)]
    [InlineData("https://shop.example.test/orders/1234", "https://shop.example.test/returns/1234", false)]
    public void APageUrlIsKeyedByItsPath(string first, string second, bool same)
    {
        static string Url(string expected) => "Microsoft.Playwright.PlaywrightException : Page URL expected to be '" + expected + "'\r\nBut was: 'https://shop.example.test/checkout' \r\n"
            + "Call log:\r\n  - Expect \"ToHaveURLAsync\" with timeout 5000ms";
        string left = Form(Url(first), Frame).Key, right = Form(Url(second), Frame).Key;
        if (same) Assert.Equal(left, right);
        else Assert.NotEqual(left, right);
        // A page assertion has no locator; the pending navigation that 1.63.0 waits for first is none.
        ErrorSignature pending = Form(Url(first) + "\r\n    - waiting for \"https://shop.example.test/cart\" navigation to finish...", Frame);
        Assert.Equal(left, pending.Key);
        Assert.DoesNotContain(pending.Parts, static part => part.Slot == 6);
    }

    private static ErrorSignature Form(string message, string? frame = null, IReadOnlyList<ErrorRule>? rules = null) =>
        ErrorForms.Read(ErrorText.ScannedLines(message), frame, rules ?? []).Form;
}
