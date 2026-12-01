using System.Text.Json;
using System.Text.Json.Nodes;
using AdoToolkit.Core.Builds;
using AdoToolkit.Core.IO;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit.Core.Tests.Configuration;

// The store without a path resolves ADOTOOLKIT_CONFIG_PATH, a process-wide variable.
[Collection(ProcessEnvironment.Name)]
public sealed class ConfigurationStoreTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void DefaultResolutionIsAlwaysIsolatedInTests()
    {
        string? configured = Environment.GetEnvironmentVariable("ADOTOOLKIT_CONFIG_PATH");
        Assert.False(string.IsNullOrWhiteSpace(configured));
        Assert.Equal(Path.GetFullPath(configured), ConfigurationStore.ResolvePath());
        Assert.StartsWith(Path.GetTempPath(), configured, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AdoToolkit", "config.json"), configured);
    }

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void ProfilesAreNormalizedSavedAndRemovedWithDefaultCleared()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        ConfigurationStore store = new();
        Assert.False(File.Exists(directory.ConfigPath));
        AdoProfile profile = store.SetProfile(new AdoProfile
        {
            Name = "sample", CollectionUri = new Uri("https://ado.example.test/Collection///"),
            DefaultProject = "Équipe Web",
        }, true, English);
        Assert.Equal("https://ado.example.test/Collection", profile.CollectionUrl);
        AdoConfiguration loaded = store.Load(English);
        Assert.Equal("sample", loaded.DefaultProfile);
        Assert.Equal("Équipe Web", loaded.Profiles["sample"].DefaultProject);
        Assert.Equal(5000, loaded.TestCases.MaximumExpandedSteps);
        Assert.Equal(524288000, loaded.TestResults.MaximumTotalAttachmentBytes);
        store.RemoveProfile("SAMPLE", English);
        Assert.Empty(store.Load(English).Profiles);
        Assert.Null(store.Load(English).DefaultProfile);
    }

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void UnknownPropertiesAtEveryLevelSurviveAWriteAndWarn()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        File.WriteAllText(directory.ConfigPath, """
        {"schemaVersion":1,"extra":{"keep":true},"profiles":{"sample":{"collectionUrl":"https://ado.example.test/Collection","extraProfile":42}},
         "testCases":{"futureLimit":7},"testResults":{"futureMode":"sample"},"reporting":{"extraLabel":"Été"}}
        """);
        ConfigurationStore store = new();
        AdoConfiguration loaded = store.Load(English);
        Assert.Equal(5, loaded.Warnings.Count);
        store.Save(loaded, English);
        JsonNode result = JsonNode.Parse(File.ReadAllText(directory.ConfigPath))!;
        Assert.True(result["extra"]!["keep"]!.GetValue<bool>());
        Assert.Equal(42, result["profiles"]!["sample"]!["extraProfile"]!.GetValue<int>());
        Assert.Equal(7, result["testCases"]!["futureLimit"]!.GetValue<int>());
        Assert.Equal("sample", result["testResults"]!["futureMode"]!.GetValue<string>());
        Assert.Equal("Été", result["reporting"]!["extraLabel"]!.GetValue<string>());
    }

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void OldSchemaMigratesInMemoryAndNewSchemaCannotBeOverwritten()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        File.WriteAllText(directory.ConfigPath, """{"schemaVersion":0}""");
        ConfigurationStore store = new();
        Assert.Equal(1, store.Load(English).SchemaVersion);
        Assert.Contains("\"schemaVersion\":0", File.ReadAllText(directory.ConfigPath), StringComparison.Ordinal);
        File.WriteAllText(directory.ConfigPath, """{"schemaVersion":2,"future":true}""");
        byte[] original = File.ReadAllBytes(directory.ConfigPath);
        Assert.True(store.Load(English).IsReadOnly);
        Assert.Throws<AdoConfigurationException>(() => store.Save(new AdoConfiguration(), English));
        Assert.Equal(original, File.ReadAllBytes(directory.ConfigPath));
    }

    [Theory]
    [Trait("Acceptance", "S0-5")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"schemaVersion\":\"future\"}")]
    [InlineData("{\"profiles\":{\"sample\":{\"collectionUrl\":\"https://ado.example.test/Collection\",\"requestTimeoutSeconds\":0}}}")]
    [InlineData("{\"profiles\":{\"sample\":{\"collectionUrl\":\"https://ado.example.test/Collection\",\"requestTimeoutSeconds\":86401}}}")]
    [InlineData("{\"profiles\":{\"sample\":{\"collectionUrl\":\"https://ado.example.test/Collection\",\"authentication\":\"Unsupported\"}}}")]
    public void RejectsInvalidConfiguration(string json)
    {
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(json, English));
    }

    // The bound on concurrent requests is 6 unless set, and a value outside 1 to 16 is a configuration error.
    [Fact]
    public void ConcurrentRequestBoundDefaultsToSixAndIsLimitedToSixteen()
    {
        Assert.Equal(6, ConfigurationStore.Parse("{}", English).TestResults.MaximumConcurrentRequests);
        Assert.Equal(6, new TestFailureQuery().MaximumConcurrentRequests);
        foreach (int valid in new[] { 1, 6, 16 })
            Assert.Equal(valid, ConfigurationStore.Parse("{\"testResults\":{\"maximumConcurrentRequests\":" + valid.ToString(CultureInfo.InvariantCulture) + "}}", English)
                .TestResults.MaximumConcurrentRequests);
        foreach (string invalid in new[] { "0", "-1", "17", "2.5", "\"6\"" })
            Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse("{\"testResults\":{\"maximumConcurrentRequests\":" + invalid + "}}", English));
        AdoConfiguration loaded = ConfigurationStore.Parse("{\"testResults\":{\"maximumConcurrentRequests\":4}}", English);
        Assert.Empty(loaded.Warnings);
        Assert.Equal(4, JsonNode.Parse(ConfigurationStore.Serialize(loaded))!["testResults"]!["maximumConcurrentRequests"]!.GetValue<int>());
    }

    // The history request budget is 500 unless set, wherever a default applies.
    [Fact]
    public void HistoryRequestBudgetDefaultsToFiveHundred()
    {
        Assert.Equal(500, ConfigurationStore.Parse("{}", English).TestResults.MaximumHistoryRequests);
        Assert.Equal(500, ConfigurationStore.Parse("{\"testResults\":{\"historyCount\":5}}", English).TestResults.MaximumHistoryRequests);
        Assert.Equal(500, new TestResultOptions().MaximumHistoryRequests);
        Assert.Equal(500, new TestFailureQuery().MaximumHistoryRequests);
    }

    // A hand-edited file with a repeated name must fail as configuration, not as an unhandled
    // ArgumentException that every command and the profile completer would surface raw.
    [Theory]
    [InlineData("{\"defaultProfile\":\"a\",\"defaultProfile\":\"b\"}")]
    [InlineData("{\"profiles\":{\"work\":{\"collectionUrl\":\"https://ado.example.test/Collection\"},\"work\":{\"collectionUrl\":\"https://ado.example.test/Other\"}}}")]
    [InlineData("{\"testResults\":{\"historyCount\":5,\"historyCount\":6}}")]
    public void DuplicatePropertyNamesAreAConfigurationError(string json)
    {
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(json, English));
        using TestDirectory directory = new();
        File.WriteAllText(directory.ConfigPath, json);
        Assert.Throws<AdoConfigurationException>(() => new ConfigurationStore(directory.ConfigPath).Load(English));
    }

    [Fact]
    public void ProfileDefaultsAreReadWithoutWarnings()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"profiles":{
          "named":{"collectionUrl":"https://ado.example.test/Collection","defaultBranch":"develop","defaultBuildDefinition":"Test_Plan",
                   "defaultTestPlanId":812,"defaultTestSuiteId":813},
          "numbered":{"collectionUrl":"https://ado.example.test/Collection","defaultBranch":"refs/heads/release/Été","defaultBuildDefinition":42}}}
        """, English);
        Assert.Empty(loaded.Warnings);
        AdoProfile named = loaded.Profiles["named"];
        Assert.Equal("develop", named.DefaultBranch);
        Assert.Equal(BuildDefinitionSelector.FromName("Test_Plan"), named.DefaultBuildDefinition);
        Assert.Null(named.DefaultBuildDefinition!.Id);
        Assert.Equal(812, named.DefaultTestPlanId);
        Assert.Equal(813, named.DefaultTestSuiteId);
        AdoProfile numbered = loaded.Profiles["numbered"];
        Assert.Equal("refs/heads/release/Été", numbered.DefaultBranch);
        Assert.Equal(42, numbered.DefaultBuildDefinition!.Id);
        Assert.Null(numbered.DefaultBuildDefinition.Name);
        Assert.Equal("42", numbered.DefaultBuildDefinition.ToString());
        Assert.Null(numbered.DefaultTestPlanId);
        Assert.Null(numbered.DefaultTestSuiteId);
    }

    [Theory]
    [InlineData("""{"collectionUrl":"https://ado.example.test/Collection"}""")]
    [InlineData("""{"collectionUrl":"https://ado.example.test/Collection","defaultBranch":null,"defaultBuildDefinition":null,"defaultTestPlanId":null,"defaultTestSuiteId":null}""")]
    public void AbsentOrNullProfileDefaultsAreUnset(string profile)
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""{"profiles":{"work":""" + profile + "}}", English);
        AdoProfile work = loaded.Profiles["work"];
        Assert.Empty(loaded.Warnings);
        Assert.Null(work.DefaultBranch);
        Assert.Null(work.DefaultBuildDefinition);
        Assert.Null(work.DefaultTestPlanId);
        Assert.Null(work.DefaultTestSuiteId);
    }

    [Theory]
    [InlineData("\"defaultBranch\":\"\"")]
    [InlineData("\"defaultBranch\":\"   \"")]
    [InlineData("\"defaultBranch\":5")]
    [InlineData("\"defaultBranch\":[\"develop\"]")]
    [InlineData("\"defaultBuildDefinition\":\"\"")]
    [InlineData("\"defaultBuildDefinition\":\" \"")]
    [InlineData("\"defaultBuildDefinition\":0")]
    [InlineData("\"defaultBuildDefinition\":-42")]
    [InlineData("\"defaultBuildDefinition\":4.5")]
    [InlineData("\"defaultBuildDefinition\":2147483648")]
    [InlineData("\"defaultBuildDefinition\":true")]
    [InlineData("\"defaultBuildDefinition\":{\"id\":42}")]
    [InlineData("\"defaultTestPlanId\":0")]
    [InlineData("\"defaultTestPlanId\":-812")]
    [InlineData("\"defaultTestPlanId\":\"812\"")]
    [InlineData("\"defaultTestPlanId\":812.5")]
    [InlineData("\"defaultTestPlanId\":2147483648")]
    [InlineData("\"defaultTestSuiteId\":0")]
    [InlineData("\"defaultTestSuiteId\":\"\"")]
    public void InvalidProfileDefaultsAreAConfigurationError(string setting)
    {
        string json = """{"profiles":{"work":{"collectionUrl":"https://ado.example.test/Collection",""" + setting + "}}}";
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(json, English));
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        File.WriteAllText(directory.ConfigPath, json);
        Assert.Throws<AdoConfigurationException>(() => new ConfigurationStore().Load(English));
    }

    // The defaults belong to a profile: misspelled names and the same names outside a profile warn.
    [Fact]
    public void MisplacedOrMisspelledProfileDefaultsWarn()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"defaultBranch":"develop","profiles":{"work":{"collectionUrl":"https://ado.example.test/Collection",
          "defaultTestPlan":812,"defaultDefinition":"Test_Plan","defaultTestSuiteId":813}},"testResults":{"defaultBranch":"main"}}
        """, English);
        Assert.Equal(
            ["Unknown configuration property retained: defaultBranch", "Unknown configuration property retained: profiles.work.defaultTestPlan",
             "Unknown configuration property retained: profiles.work.defaultDefinition", "Unknown configuration property retained: testResults.defaultBranch"],
            loaded.Warnings);
        Assert.Equal(813, loaded.Profiles["work"].DefaultTestSuiteId);
        Assert.Null(loaded.Profiles["work"].DefaultTestPlanId);
    }

    // reporting.errorRules: named rules of wildcard patterns, generic unless they say otherwise.
    [Fact]
    public void ErrorRulesAreReadWithTheirPatternsAndKind()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"reporting":{"errorRules":[
          {"name":"Home page did not load","patterns":["Home page did not load within * seconds","La page d'accueil ne s'est pas chargée en moins de * secondes"]},
          {"name":"Login banner text","generic":false,"patterns":["*Expected:<Welcome*"]}]}}
        """, English);
        Assert.Empty(loaded.Warnings);
        Assert.Equal(["Home page did not load", "Login banner text"], loaded.Reporting.ErrorRules.Select(static rule => rule.Name));
        Assert.Equal(["Home page did not load within * seconds", "La page d'accueil ne s'est pas chargée en moins de * secondes"], loaded.Reporting.ErrorRules[0].Patterns);
        Assert.True(loaded.Reporting.ErrorRules[0].Generic);
        Assert.False(loaded.Reporting.ErrorRules[1].Generic);
        Assert.Empty(ConfigurationStore.Parse("{}", English).Reporting.ErrorRules);
        Assert.Empty(ConfigurationStore.Parse("""{"reporting":{"errorRules":null}}""", English).Reporting.ErrorRules);
    }

    // The error names the rule and the property, since the guide's limits apply to each.
    [Theory]
    [InlineData("""{"errorRules":{}}""", "reporting.errorRules")]
    [InlineData("""{"errorRules":[42]}""", "reporting.errorRules[0]")]
    [InlineData("""{"errorRules":[{"patterns":["a"]}]}""", "reporting.errorRules[0].name")]
    [InlineData("""{"errorRules":[{"name":"  ","patterns":["a"]}]}""", "reporting.errorRules[0].name")]
    [InlineData("""{"errorRules":[{"name":7,"patterns":["a"]}]}""", "reporting.errorRules[0].name")]
    [InlineData("""{"errorRules":[{"name":"A"}]}""", "reporting.errorRules[0].patterns")]
    [InlineData("""{"errorRules":[{"name":"A","patterns":[]}]}""", "reporting.errorRules[0].patterns")]
    [InlineData("""{"errorRules":[{"name":"A","patterns":"a"}]}""", "reporting.errorRules[0].patterns")]
    [InlineData("""{"errorRules":[{"name":"A","patterns":["a"," "]}]}""", "reporting.errorRules[0].patterns[1]")]
    [InlineData("""{"errorRules":[{"name":"A","patterns":[5]}]}""", "reporting.errorRules[0].patterns[0]")]
    [InlineData("""{"errorRules":[{"name":"A","patterns":["a"],"generic":"yes"}]}""", "reporting.errorRules[0].generic")]
    [InlineData("""{"errorRules":[{"name":"Home","patterns":["a"]},{"name":"HOME","patterns":["b"]}]}""", "reporting.errorRules[1].name")]
    public void AnInvalidErrorRuleNamesItsPlace(string reporting, string path)
    {
        AdoConfigurationException error = Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse("{\"reporting\":" + reporting + "}", English));
        Assert.Equal(Messages.Get(AdoMessage.InvalidConfiguration, English, path), error.Message);
    }

    // At most 100 rules, names of 100 characters, 20 patterns per rule and 500 characters per pattern.
    [Fact]
    public void ErrorRulesHaveLimits()
    {
        static string Rule(string name, int patterns, int length) =>
            "{\"name\":\"" + name + "\",\"patterns\":[" + string.Join(',', Enumerable.Repeat("\"" + new string('x', length) + "\"", patterns)) + "]}";
        static string Rules(IEnumerable<string> rules) => "{\"reporting\":{\"errorRules\":[" + string.Join(',', rules) + "]}}";
        Assert.Equal(100, ConfigurationStore.Parse(Rules(Enumerable.Range(0, 100).Select(static index => Rule("R" + index.ToString(CultureInfo.InvariantCulture), 1, 1))), English)
            .Reporting.ErrorRules.Count);
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Rules(Enumerable.Range(0, 101).Select(static index => Rule("R" + index.ToString(CultureInfo.InvariantCulture), 1, 1))), English));
        Assert.Single(ConfigurationStore.Parse(Rules([Rule(new string('n', 100), 20, 500)]), English).Reporting.ErrorRules);
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Rules([Rule(new string('n', 101), 1, 1)]), English));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Rules([Rule("A", 21, 1)]), English));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Rules([Rule("A", 1, 501)]), English));
    }

    [Fact]
    public void UnknownKeysOfAnErrorRuleWarnWithTheirPath()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""{"reporting":{"errorRules":[{"name":"A","patterns":["a"],"color":"red"}]}}""", English);
        Assert.Equal(["Unknown configuration property retained: reporting.errorRules[0].color"], loaded.Warnings);
    }

    // Rules set only through the typed options are written too; true, the default of generic, is not.
    [Fact]
    public void TypedErrorRulesAreWrittenAndReadBack()
    {
        AdoConfiguration typed = new()
        {
            Reporting = new ReportingOptions
            {
                ErrorRules = [new ErrorRuleOptions { Name = "Home", Patterns = ["Home*"] }, new ErrorRuleOptions { Name = "Banner", Patterns = ["*Welcome*", "*Bienvenue*"], Generic = false }],
            },
        };
        byte[] bytes = ConfigurationStore.Serialize(typed);
        AdoConfiguration parsed = ConfigurationStore.Parse(Encoding.UTF8.GetString(bytes), English);
        Assert.Equal(["Home", "Banner"], parsed.Reporting.ErrorRules.Select(static rule => rule.Name));
        Assert.Equal(["*Welcome*", "*Bienvenue*"], parsed.Reporting.ErrorRules[1].Patterns);
        Assert.Equal([true, false], parsed.Reporting.ErrorRules.Select(static rule => rule.Generic));
        JsonNode written = JsonNode.Parse(bytes)!["reporting"]!["errorRules"]!;
        Assert.Null(written[0]!["generic"]);
        Assert.False(written[1]!["generic"]!.GetValue<bool>());
        // No rule, and none in the file: the key stays out.
        Assert.Null(JsonNode.Parse(ConfigurationStore.Serialize(new AdoConfiguration()))!["reporting"]!["errorRules"]);
    }

    // reporting.groupLanguages: the patterns of the English and the French groups.
    [Fact]
    public void GroupLanguagesAreReadAsDeclared()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""{"reporting":{"groupLanguages":{"en":["Tests_EN","*English*"],"fr":["Tests_FR"]}}}""", English);
        Assert.Empty(loaded.Warnings);
        Assert.Equal(["Tests_EN", "*English*"], loaded.Reporting.GroupLanguages!.English);
        Assert.Equal(["Tests_FR"], loaded.Reporting.GroupLanguages.French);
        Assert.Null(ConfigurationStore.Parse("{}", English).Reporting.GroupLanguages);
        Assert.Null(ConfigurationStore.Parse("""{"reporting":{"groupLanguages":null}}""", English).Reporting.GroupLanguages);
    }

    [Theory]
    [InlineData("""{"groupLanguages":[]}""", "reporting.groupLanguages")]
    [InlineData("""{"groupLanguages":{"fr":["Tests_FR"]}}""", "reporting.groupLanguages.en")]
    [InlineData("""{"groupLanguages":{"en":["Tests_EN"]}}""", "reporting.groupLanguages.fr")]
    [InlineData("""{"groupLanguages":{"en":[],"fr":["Tests_FR"]}}""", "reporting.groupLanguages.en")]
    [InlineData("""{"groupLanguages":{"en":"Tests_EN","fr":["Tests_FR"]}}""", "reporting.groupLanguages.en")]
    [InlineData("""{"groupLanguages":{"en":["Tests_EN"],"fr":["Tests_FR"," "]}}""", "reporting.groupLanguages.fr[1]")]
    [InlineData("""{"groupLanguages":{"en":[5],"fr":["Tests_FR"]}}""", "reporting.groupLanguages.en[0]")]
    public void AnInvalidGroupLanguageNamesItsPlace(string reporting, string path)
    {
        AdoConfigurationException error = Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse("{\"reporting\":" + reporting + "}", English));
        Assert.Equal(Messages.Get(AdoMessage.InvalidConfiguration, English, path), error.Message);
    }

    // At most 20 patterns of 200 characters each per language; another language key warns.
    [Fact]
    public void GroupLanguagesHaveLimits()
    {
        static string Languages(int count, int length, string extra = "") => "{\"reporting\":{\"groupLanguages\":{\"en\":["
            + string.Join(',', Enumerable.Repeat("\"" + new string('e', length) + "\"", count)) + "],\"fr\":[\"Tests_FR\"]" + extra + "}}}";
        Assert.Equal(20, ConfigurationStore.Parse(Languages(20, 200), English).Reporting.GroupLanguages!.English.Count);
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Languages(21, 1), English));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Languages(1, 201), English));
        Assert.Equal(["Unknown configuration property retained: reporting.groupLanguages.de"],
            ConfigurationStore.Parse(Languages(1, 1, ",\"de\":[\"Tests_DE\"]"), English).Warnings);
    }

    // reporting.knownIssues: each entry names its collection as a profile does, and its work item.
    [Fact]
    public void KnownIssuesAreReadWithTheirCollection()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"reporting":{"knownIssues":[
          {"collectionUrl":" https://ADO.example.test/Collection/ ","workItem":4211,"signatures":["E1-0123456789ABCDEF"," e1-fedcba9876543210"]},
          {"collectionUrl":"https://ado.example.test/Collection","workItem":4300,"patterns":["*shop.example.test*refused*"]}]}}
        """, English);
        Assert.Empty(loaded.Warnings);
        KnownIssueOptions first = loaded.Reporting.KnownIssues[0];
        Assert.Equal(new Uri("https://ado.example.test/Collection"), first.CollectionUri);
        Assert.Equal(4211, first.WorkItem);
        Assert.Equal(["e1-0123456789abcdef", "e1-fedcba9876543210"], first.Signatures);
        Assert.Empty(first.Patterns);
        Assert.Equal(["*shop.example.test*refused*"], loaded.Reporting.KnownIssues[1].Patterns);
        Assert.Empty(loaded.Reporting.KnownIssues[1].Signatures);
        Assert.Empty(ConfigurationStore.Parse("{}", English).Reporting.KnownIssues);
        Assert.Empty(ConfigurationStore.Parse("""{"reporting":{"knownIssues":null}}""", English).Reporting.KnownIssues);
    }

    // One ID means one work item in one collection: twice in a collection is an error, once in each
    // of two collections is two entries.
    [Fact]
    public void AWorkItemIsUniqueInItsCollectionOnly()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"reporting":{"knownIssues":[
          {"collectionUrl":"https://ado.example.test/Collection","workItem":4211,"signatures":["e1-0123456789abcdef"]},
          {"collectionUrl":"https://second.example.test/Other","workItem":4211,"signatures":["e1-0123456789abcdef"]}]}}
        """, English);
        Assert.Equal(2, loaded.Reporting.KnownIssues.Count);
        AdoConfigurationException error = Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse("""
        {"reporting":{"knownIssues":[
          {"collectionUrl":"https://ado.example.test/Collection/","workItem":4211,"signatures":["e1-0123456789abcdef"]},
          {"collectionUrl":"https://ADO.example.test/Collection","workItem":4211,"patterns":["*refused*"]}]}}
        """, English));
        Assert.Equal(Messages.Get(AdoMessage.InvalidConfiguration, English, "reporting.knownIssues[1].workItem"), error.Message);
    }

    [Theory]
    [InlineData("""{"knownIssues":{}}""", "reporting.knownIssues")]
    [InlineData("""{"knownIssues":[42]}""", "reporting.knownIssues[0]")]
    [InlineData("""{"knownIssues":[{"workItem":1,"signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].collectionUrl")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"ftp://ado.example.test/Collection","workItem":1,"signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].collectionUrl")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection/_apis","workItem":1,"signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].collectionUrl")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].workItem")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":0,"signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].workItem")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":"12","signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].workItem")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1.5,"signatures":["e1-0123456789abcdef"]}]}""", "reporting.knownIssues[0].workItem")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"signatures":"e1-0123456789abcdef"}]}""", "reporting.knownIssues[0].signatures")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"signatures":["e1-0123456789abcdef","e1-0123"]}]}""", "reporting.knownIssues[0].signatures[1]")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"signatures":[7]}]}""", "reporting.knownIssues[0].signatures[0]")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"patterns":["*a*"," "]}]}""", "reporting.knownIssues[0].patterns[1]")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"patterns":"*a*"}]}""", "reporting.knownIssues[0].patterns")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1}]}""", "reporting.knownIssues[0]")]
    [InlineData("""{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":1,"signatures":[],"patterns":[]}]}""", "reporting.knownIssues[0]")]
    public void AnInvalidKnownIssueNamesItsPlace(string reporting, string path)
    {
        AdoConfigurationException error = Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse("{\"reporting\":" + reporting + "}", English));
        Assert.Equal(Messages.Get(AdoMessage.InvalidConfiguration, English, path), error.Message);
    }

    // At most 200 entries, 50 signatures and 20 patterns of 500 characters per entry.
    [Fact]
    public void KnownIssuesHaveLimits()
    {
        static string Entry(int id, int signatures, int patterns, int length) =>
            "{\"collectionUrl\":\"https://ado.example.test/Collection\",\"workItem\":" + id.ToString(CultureInfo.InvariantCulture)
            + ",\"signatures\":[" + string.Join(',', Enumerable.Range(0, signatures).Select(static index => "\"e1-" + index.ToString("x16", CultureInfo.InvariantCulture) + "\""))
            + "],\"patterns\":[" + string.Join(',', Enumerable.Repeat("\"" + new string('p', length) + "\"", patterns)) + "]}";
        static string Issues(IEnumerable<string> entries) => "{\"reporting\":{\"knownIssues\":[" + string.Join(',', entries) + "]}}";
        Assert.Equal(200, ConfigurationStore.Parse(Issues(Enumerable.Range(1, 200).Select(static id => Entry(id, 1, 0, 1))), English).Reporting.KnownIssues.Count);
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Issues(Enumerable.Range(1, 201).Select(static id => Entry(id, 1, 0, 1))), English));
        KnownIssueOptions full = Assert.Single(ConfigurationStore.Parse(Issues([Entry(1, 50, 20, 500)]), English).Reporting.KnownIssues);
        Assert.Equal((50, 20), (full.Signatures.Count, full.Patterns.Count));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Issues([Entry(1, 51, 0, 1)]), English));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Issues([Entry(1, 1, 21, 1)]), English));
        Assert.Throws<AdoConfigurationException>(() => ConfigurationStore.Parse(Issues([Entry(1, 0, 1, 501)]), English));
    }

    // A signature of another scheme still loads, and warns with its place: it matches no error.
    [Fact]
    public void ASignatureOfAnotherSchemeWarnsWithItsPlace()
    {
        AdoConfiguration loaded = ConfigurationStore.Parse("""
        {"reporting":{"knownIssues":[{"collectionUrl":"https://ado.example.test/Collection","workItem":4211,
          "signatures":["e1-0123456789abcdef","e2-0123456789abcdef"],"color":"red"}]}}
        """, English);
        Assert.Equal(["Unknown configuration property retained: reporting.knownIssues[0].color",
            Messages.Get(AdoMessage.OtherSignatureScheme, English, "reporting.knownIssues[0].signatures[1]", 2, 1)], loaded.Warnings);
        Assert.Equal(["e1-0123456789abcdef", "e2-0123456789abcdef"], Assert.Single(loaded.Reporting.KnownIssues).Signatures);
        Assert.Equal("reporting.knownIssues[0].signatures[1] is a signature of scheme 2, and this version writes scheme 1: it matches no error.", loaded.Warnings[1]);
    }

    // Languages and known issues set only through the typed options are written too, and read back.
    [Fact]
    public void TypedLanguagesAndKnownIssuesAreWrittenAndReadBack()
    {
        AdoConfiguration typed = new()
        {
            Reporting = new ReportingOptions
            {
                GroupLanguages = new GroupLanguageOptions { English = ["Tests_EN"], French = ["Tests_FR", "*Français*"] },
                KnownIssues =
                [
                    new KnownIssueOptions { CollectionUri = new Uri("https://ado.example.test/Collection"), WorkItem = 4211, Signatures = ["e1-0123456789abcdef"] },
                    new KnownIssueOptions { CollectionUri = new Uri("https://second.example.test/Other"), WorkItem = 4211, Patterns = ["*refused*"] },
                ],
            },
        };
        byte[] bytes = ConfigurationStore.Serialize(typed);
        AdoConfiguration parsed = ConfigurationStore.Parse(Encoding.UTF8.GetString(bytes), English);
        Assert.Equal(["Tests_FR", "*Français*"], parsed.Reporting.GroupLanguages!.French);
        Assert.Equal([(new Uri("https://ado.example.test/Collection"), 4211), (new Uri("https://second.example.test/Other"), 4211)],
            parsed.Reporting.KnownIssues.Select(static issue => (issue.CollectionUri, issue.WorkItem)));
        Assert.Equal(["e1-0123456789abcdef"], parsed.Reporting.KnownIssues[0].Signatures);
        Assert.Equal(["*refused*"], parsed.Reporting.KnownIssues[1].Patterns);
        JsonNode written = JsonNode.Parse(bytes)!["reporting"]!["knownIssues"]!;
        Assert.Null(written[0]!["patterns"]);
        Assert.Null(written[1]!["signatures"]);
        // Nothing to write, and nothing in the file: both keys stay out.
        JsonNode empty = JsonNode.Parse(ConfigurationStore.Serialize(new AdoConfiguration()))!["reporting"]!;
        Assert.Null(empty["groupLanguages"]);
        Assert.Null(empty["knownIssues"]);
    }

    // A file written before the defaults existed saves byte for byte as it was read.
    [Fact]
    public void FileWithoutProfileDefaultsSavesUnchanged()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        string original = JsonNode.Parse(CompleteConfiguration)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(directory.ConfigPath, original);
        ConfigurationStore store = new();
        store.Save(store.Load(English), English);
        Assert.Equal(original, File.ReadAllText(directory.ConfigPath));
    }

    // Without rules, the key stays as the file wrote it: absent, null or empty.
    [Theory]
    [InlineData("")]
    [InlineData(",\"errorRules\":null")]
    [InlineData(",\"errorRules\":[]")]
    public void FileWithoutErrorRulesSavesUnchanged(string rules)
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        int start = CompleteConfiguration.IndexOf(",\"errorRules\":[", StringComparison.Ordinal);
        string json = CompleteConfiguration[..start] + rules + "}}";
        string original = JsonNode.Parse(json)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(directory.ConfigPath, original);
        ConfigurationStore store = new();
        store.Save(store.Load(English), English);
        Assert.Equal(original, File.ReadAllText(directory.ConfigPath));
    }

    // A reporting key written as null declares nothing, as an absent one does, and stays as written.
    [Fact]
    public void ReportingKeysWrittenAsNullSaveUnchanged()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        const string Culture = "\"culture\":\"fr-CA\"";
        int end = CompleteConfiguration.IndexOf(Culture, StringComparison.Ordinal) + Culture.Length;
        string json = CompleteConfiguration[..end] + ",\"groupLanguages\":null,\"knownIssues\":null,\"errorRules\":null}}";
        string original = JsonNode.Parse(json)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(directory.ConfigPath, original);
        ConfigurationStore store = new();
        AdoConfiguration loaded = store.Load(English);
        Assert.Null(loaded.Reporting.GroupLanguages);
        Assert.Empty(loaded.Reporting.KnownIssues);
        store.Save(loaded, English);
        Assert.Equal(original, File.ReadAllText(directory.ConfigPath));
    }

    [Fact]
    public void SettingAndClearingProfileDefaultsKeepsEveryOtherSetting()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        File.WriteAllText(directory.ConfigPath, CompleteConfiguration);
        ConfigurationStore store = new();
        AdoProfile before = store.Load(English).Profiles["work"];
        AdoProfile saved = store.SetProfile(new AdoProfile
        {
            Name = "work", CollectionUri = before.CollectionUri, DefaultProject = before.DefaultProject,
            DefaultBranch = "develop", DefaultBuildDefinition = BuildDefinitionSelector.FromName("Test_Plan"),
            DefaultTestPlanId = 812, DefaultTestSuiteId = 813, RequestTimeoutSeconds = before.RequestTimeoutSeconds,
        }, false, English);
        Assert.Equal("develop", saved.DefaultBranch);
        JsonNode written = JsonNode.Parse(File.ReadAllText(directory.ConfigPath))!;
        JsonNode work = written["profiles"]!["work"]!;
        Assert.Equal("develop", work["defaultBranch"]!.GetValue<string>());
        Assert.Equal(JsonValueKind.String, work["defaultBuildDefinition"]!.GetValueKind());
        Assert.Equal("Test_Plan", work["defaultBuildDefinition"]!.GetValue<string>());
        Assert.Equal(812, work["defaultTestPlanId"]!.GetValue<int>());
        Assert.Equal(813, work["defaultTestSuiteId"]!.GetValue<int>());
        JsonNode expected = JsonNode.Parse(CompleteConfiguration)!;
        foreach (string key in new[] { "defaultBranch", "defaultBuildDefinition", "defaultTestPlanId", "defaultTestSuiteId" })
            expected["profiles"]!["work"]!.AsObject()[key] = work[key]!.DeepClone();
        Assert.True(JsonNode.DeepEquals(expected, written));
        Assert.Equal("develop", store.Load(English).Profiles["work"].DefaultBranch);

        store.SetProfile(new AdoProfile
        {
            Name = "work", CollectionUri = before.CollectionUri, DefaultProject = before.DefaultProject,
            DefaultBuildDefinition = BuildDefinitionSelector.FromId(42), RequestTimeoutSeconds = before.RequestTimeoutSeconds,
        }, false, English);
        JsonNode numbered = JsonNode.Parse(File.ReadAllText(directory.ConfigPath))!["profiles"]!["work"]!;
        Assert.Equal(JsonValueKind.Number, numbered["defaultBuildDefinition"]!.GetValueKind());
        Assert.Equal(42, store.Load(English).Profiles["work"].DefaultBuildDefinition!.Id);

        store.SetProfile(before, false, English);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(CompleteConfiguration), JsonNode.Parse(File.ReadAllText(directory.ConfigPath))));
    }

    // Every setting that Save writes, with values other than the defaults, plus unknown properties.
    private const string CompleteConfiguration = """
    {"schemaVersion":1,"defaultProfile":"work","future":{"keep":true},
     "profiles":{
       "work":{"collectionUrl":"https://ado.example.test/Collection","defaultProject":"Équipe Web","authentication":"WindowsIntegrated",
               "requestTimeoutSeconds":45,"note":"kept"},
       "other":{"collectionUrl":"https://second.example.test/Other","defaultProject":null,"authentication":"WindowsIntegrated",
                "requestTimeoutSeconds":100}},
     "testCases":{"maximumSharedStepDepth":4,"maximumExpandedSteps":900,"maximumResolvedWorkItems":300},
     "testResults":{"historyCount":20,"historyScope":"AllBranches","maximumReportedFailures":50,"maximumHistoryRequests":60,
                    "maximumAttachmentBytes":1000,"maximumTotalAttachmentBytes":2000,"maximumInlineJsonBytes":300,"maximumInlineTotalBytes":400,
                    "maximumConcurrentRequests":3},
     "reporting":{"culture":"fr-CA",
       "groupLanguages":{"en":["Tests_EN","*English*"],"fr":["Tests_FR"],"note":"kept"},
       "knownIssues":[
         {"collectionUrl":"https://ado.example.test/Collection","workItem":4211,"signatures":["e1-0123456789abcdef"],"note":"kept"},
         {"collectionUrl":"https://second.example.test/Other","workItem":4211,"patterns":["*shop.example.test*refused*"]},
         {"collectionUrl":"https://ado.example.test/Collection","workItem":4300,"signatures":["e1-fedcba9876543210"],"patterns":["*Timeout*ms exceeded*"]}],"errorRules":[
       {"name":"Home page did not load","patterns":["Home page did not load within * seconds","La page d'accueil ne s'est pas chargée en moins de * secondes"],
        "note":"kept"},
       {"name":"Login banner text","generic":false,"patterns":["*Expected:<Welcome*"]},
       {"name":"Server busy","generic":true,"patterns":["*503*"]}]}}
    """;

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void FailedValidationPreservesExistingBytesAndRemovesTemporaryFile()
    {
        using TestDirectory directory = TestDirectory.WithConfigurationPath();
        ConfigurationStore initial = new();
        initial.Save(new AdoConfiguration(), English);
        byte[] original = File.ReadAllBytes(directory.ConfigPath);
        ConfigurationStore failing = new(directory.ConfigPath, _ => throw new InvalidOperationException("injected"));
        Assert.Throws<InvalidOperationException>(() => failing.Save(new AdoConfiguration(), English));
        Assert.Equal(original, File.ReadAllBytes(directory.ConfigPath));
        Assert.Single(Directory.GetFiles(directory.Root));
    }

    [Fact]
    [Trait("Acceptance", "S0-5")]
    public void LockedDestinationRaisesLocalizedFileErrorAndLeavesNoTemporaryFile()
    {
        using TestDirectory directory = new();
        File.WriteAllText(directory.ConfigPath, "original");
        using (FileStream locked = new(directory.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            AdoFileOutputException error = Assert.Throws<AdoFileOutputException>(() =>
                AtomicFileReplace.Write(directory.ConfigPath, Encoding.UTF8.GetBytes("replacement"), English));
            Assert.Contains(directory.ConfigPath, error.Message, StringComparison.Ordinal);
        }
        Assert.Equal("original", File.ReadAllText(directory.ConfigPath));
        Assert.Single(Directory.GetFiles(directory.Root));
    }
}
