using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AdoToolkit.Core.Builds;
using AdoToolkit.Core.Connections;
using AdoToolkit.Core.IO;
using AdoToolkit.Core.Reporting.Errors;

namespace AdoToolkit.Core.Configuration;

public sealed class ConfigurationStore
{
    private readonly Action<string>? validateBeforeCommit;
    public string FilePath { get; }

    public ConfigurationStore() : this(ResolvePath()) { }

    public ConfigurationStore(string path, Action<string>? validateBeforeCommit = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        FilePath = Path.GetFullPath(path);
        this.validateBeforeCommit = validateBeforeCommit;
    }

    public static string ResolvePath()
    {
        string? overridden = Environment.GetEnvironmentVariable("ADOTOOLKIT_CONFIG_PATH");
        return Path.GetFullPath(string.IsNullOrWhiteSpace(overridden)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AdoToolkit", "config.json")
            : overridden);
    }

    public AdoConfiguration Load(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        try
        {
            return File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath), culture) : new AdoConfiguration();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new AdoConfigurationException(Messages.Get(AdoMessage.InvalidConfiguration, culture, FilePath), error);
        }
    }

    public static AdoConfiguration Parse(string json, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(culture);
        try
        {
            JsonObject root = JsonNode.Parse(json)?.AsObject() ?? throw new JsonException();
            int schema = root["schemaVersion"]?.GetValue<int>() ?? 0;
            if (schema < 0) throw new JsonException("schemaVersion");
            List<string> warnings = [];
            WarnUnknown(root, ["schemaVersion", "defaultProfile", "profiles", "testCases", "testResults", "reporting"], "", culture, warnings);
            Dictionary<string, AdoProfile> profiles = new(StringComparer.OrdinalIgnoreCase);
            foreach ((string name, JsonNode? value) in Object(root, "profiles"))
            {
                JsonObject profile = value?.AsObject() ?? throw new JsonException("profiles");
                WarnUnknown(profile, ["collectionUrl", "defaultProject", "defaultBranch", "defaultBuildDefinition", "defaultTestPlanId",
                    "defaultTestSuiteId", "authentication", "requestTimeoutSeconds"], "profiles." + name + ".", culture, warnings);
                CollectionUrlNormalizationResult normalized = CollectionUrlNormalizer.Normalize(profile["collectionUrl"]?.GetValue<string>() ?? "", culture);
                warnings.AddRange(normalized.Warnings);
                string authentication = profile["authentication"]?.GetValue<string>() ?? "WindowsIntegrated";
                if (!authentication.Equals("WindowsIntegrated", StringComparison.OrdinalIgnoreCase)) throw new JsonException("authentication");
                if (!profiles.TryAdd(name, new AdoProfile
                {
                    Name = name,
                    CollectionUri = normalized.CollectionUri,
                    DefaultProject = profile["defaultProject"]?.GetValue<string>(),
                    DefaultBranch = OptionalText(profile, "defaultBranch"),
                    DefaultBuildDefinition = OptionalDefinition(profile, "defaultBuildDefinition"),
                    DefaultTestPlanId = OptionalId(profile, "defaultTestPlanId"),
                    DefaultTestSuiteId = OptionalId(profile, "defaultTestSuiteId"),
                    Authentication = "WindowsIntegrated",
                    RequestTimeoutSeconds = checked((int)Positive(profile, "requestTimeoutSeconds", 100,
                        AdoConnection.MaximumRequestTimeoutSeconds)),
                })) throw new JsonException("profiles");
            }
            JsonObject cases = Object(root, "testCases");
            JsonObject results = Object(root, "testResults");
            JsonObject reporting = Object(root, "reporting");
            WarnUnknown(cases, ["maximumSharedStepDepth", "maximumExpandedSteps", "maximumResolvedWorkItems"], "testCases.", culture, warnings);
            WarnUnknown(results, ["historyCount", "historyScope", "maximumReportedFailures", "maximumHistoryRequests", "maximumAttachmentBytes", "maximumTotalAttachmentBytes", "maximumInlineJsonBytes", "maximumInlineTotalBytes", "maximumConcurrentRequests"], "testResults.", culture, warnings);
            WarnUnknown(reporting, ["culture", "errorRules", "groupLanguages", "knownIssues"], "reporting.", culture, warnings);
            return new AdoConfiguration
            {
                SchemaVersion = Math.Max(1, schema),
                DefaultProfile = root["defaultProfile"]?.GetValue<string>(),
                Profiles = profiles,
                TestCases = new TestCaseOptions
                {
                    MaximumSharedStepDepth = checked((int)Positive(cases, "maximumSharedStepDepth", 10)),
                    MaximumExpandedSteps = checked((int)Positive(cases, "maximumExpandedSteps", 5000)),
                    MaximumResolvedWorkItems = checked((int)Positive(cases, "maximumResolvedWorkItems", 10000)),
                },
                TestResults = new TestResultOptions
                {
                    HistoryCount = checked((int)Positive(results, "historyCount", 10)),
                    HistoryScope = results["historyScope"]?.GetValue<string>() ?? "SameBranch",
                    MaximumReportedFailures = checked((int)Positive(results, "maximumReportedFailures", 1000)),
                    MaximumHistoryRequests = checked((int)Positive(results, "maximumHistoryRequests", 500)),
                    MaximumAttachmentBytes = Positive(results, "maximumAttachmentBytes", 52428800),
                    MaximumTotalAttachmentBytes = Positive(results, "maximumTotalAttachmentBytes", 524288000),
                    MaximumInlineJsonBytes = Positive(results, "maximumInlineJsonBytes", 262144),
                    MaximumInlineTotalBytes = Positive(results, "maximumInlineTotalBytes", 8388608),
                    MaximumConcurrentRequests = checked((int)Positive(results, "maximumConcurrentRequests",
                        TestResultOptions.DefaultMaximumConcurrentRequests, TestResultOptions.MaximumConcurrentRequestsLimit)),
                },
                Reporting = new ReportingOptions
                {
                    Culture = reporting["culture"]?.GetValue<string>(),
                    ErrorRules = ErrorRules(reporting, culture, warnings),
                    GroupLanguages = GroupLanguages(reporting, culture, warnings),
                    KnownIssues = KnownIssues(reporting, culture, warnings),
                },
                Warnings = warnings.AsReadOnly(),
                Preserved = root.DeepClone().AsObject(),
            };
        }
        // JsonObject raises ArgumentException for a repeated property name when it is first read.
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or OverflowException
            or ArgumentException)
        {
            throw new AdoConfigurationException(Messages.Get(AdoMessage.InvalidConfiguration, culture, error.GetType().Name), error);
        }
    }

    public void Save(AdoConfiguration configuration, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(culture);
        // Refuse overwriting a newer on-disk schema even if the caller holds an older snapshot.
        AdoConfiguration existing = Load(culture);
        int schema = Math.Max(existing.SchemaVersion, configuration.SchemaVersion);
        if (schema > 1) throw new AdoConfigurationException(Messages.Get(AdoMessage.NewerConfiguration, culture, schema));
        byte[] bytes = Serialize(configuration);
        AtomicFileReplace.Write(FilePath, bytes, culture, temporary =>
        {
            _ = Parse(File.ReadAllText(temporary), culture);
            validateBeforeCommit?.Invoke(temporary);
        });
    }

    public AdoProfile SetProfile(AdoProfile profile, bool makeDefault, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(profile.Name);
        AdoConfiguration existing = Load(culture);
        Dictionary<string, AdoProfile> profiles = new(existing.Profiles, StringComparer.OrdinalIgnoreCase) { [profile.Name] = profile };
        AdoConfiguration updated = Copy(existing, profiles, makeDefault ? profile.Name : existing.DefaultProfile);
        // Round-trip validation also normalizes URLs and checks timeout/authentication.
        AdoConfiguration validated = Parse(Encoding.UTF8.GetString(Serialize(updated)), culture);
        Save(validated, culture);
        return validated.Profiles[profile.Name];
    }

    public void RemoveProfile(string name, CultureInfo culture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(culture);
        AdoConfiguration existing = Load(culture);
        Dictionary<string, AdoProfile> profiles = new(existing.Profiles, StringComparer.OrdinalIgnoreCase);
        if (!profiles.Remove(name)) throw new AdoConfigurationException(Messages.Get(AdoMessage.MissingProfile, culture, name));
        Save(Copy(existing, profiles, string.Equals(existing.DefaultProfile, name, StringComparison.OrdinalIgnoreCase) ? null : existing.DefaultProfile), culture);
    }

    public static byte[] Serialize(AdoConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        JsonObject root = configuration.Preserved.DeepClone().AsObject();
        root["schemaVersion"] = configuration.SchemaVersion;
        root["defaultProfile"] = configuration.DefaultProfile;
        JsonObject originalProfiles = Object(root, "profiles");
        JsonObject profiles = [];
        foreach ((string name, AdoProfile profile) in configuration.Profiles)
        {
            JsonObject node = originalProfiles[name]?.DeepClone().AsObject() ?? [];
            node["collectionUrl"] = profile.CollectionUri.AbsoluteUri;
            node["defaultProject"] = profile.DefaultProject;
            // Unset defaults are removed, not written as null, so files without them stay unchanged.
            SetOrRemove(node, "defaultBranch", profile.DefaultBranch);
            SetOrRemove(node, "defaultBuildDefinition", profile.DefaultBuildDefinition switch
            {
                { Id: int id } => id,
                { Name: string definition } => definition,
                _ => null,
            });
            SetOrRemove(node, "defaultTestPlanId", profile.DefaultTestPlanId);
            SetOrRemove(node, "defaultTestSuiteId", profile.DefaultTestSuiteId);
            node["authentication"] = profile.Authentication;
            node["requestTimeoutSeconds"] = profile.RequestTimeoutSeconds;
            profiles[name] = node;
        }
        root["profiles"] = profiles;
        JsonObject cases = Object(root, "testCases");
        cases["maximumSharedStepDepth"] = configuration.TestCases.MaximumSharedStepDepth;
        cases["maximumExpandedSteps"] = configuration.TestCases.MaximumExpandedSteps;
        cases["maximumResolvedWorkItems"] = configuration.TestCases.MaximumResolvedWorkItems;
        root["testCases"] = cases.DeepClone();
        JsonObject results = Object(root, "testResults");
        results["historyCount"] = configuration.TestResults.HistoryCount;
        results["historyScope"] = configuration.TestResults.HistoryScope;
        results["maximumReportedFailures"] = configuration.TestResults.MaximumReportedFailures;
        results["maximumHistoryRequests"] = configuration.TestResults.MaximumHistoryRequests;
        results["maximumAttachmentBytes"] = configuration.TestResults.MaximumAttachmentBytes;
        results["maximumTotalAttachmentBytes"] = configuration.TestResults.MaximumTotalAttachmentBytes;
        results["maximumInlineJsonBytes"] = configuration.TestResults.MaximumInlineJsonBytes;
        results["maximumInlineTotalBytes"] = configuration.TestResults.MaximumInlineTotalBytes;
        results["maximumConcurrentRequests"] = configuration.TestResults.MaximumConcurrentRequests;
        root["testResults"] = results.DeepClone();
        JsonObject reporting = Object(root, "reporting");
        reporting["culture"] = configuration.Reporting.Culture;
        // The key stays as it was, or out, when there is no rule to write and the file had none.
        if (configuration.Reporting.ErrorRules.Count > 0 || reporting["errorRules"] is JsonArray { Count: > 0 })
            reporting["errorRules"] = ErrorRules(reporting["errorRules"] as JsonArray, configuration.Reporting.ErrorRules);
        // Languages no longer declared leave the file; a key written as null stays as written.
        if (configuration.Reporting.GroupLanguages is { } languages)
            reporting["groupLanguages"] = GroupLanguages(reporting["groupLanguages"] as JsonObject, languages);
        else if (reporting["groupLanguages"] is JsonObject) reporting.Remove("groupLanguages");
        if (configuration.Reporting.KnownIssues.Count > 0 || reporting["knownIssues"] is JsonArray { Count: > 0 })
            reporting["knownIssues"] = KnownIssues(reporting["knownIssues"] as JsonArray, configuration.Reporting.KnownIssues);
        root["reporting"] = reporting.DeepClone();
        return Encoding.UTF8.GetBytes(root.ToJsonString(JsonOptions));
    }

    // Each rule starts from the node of the same name as read, so its unknown keys survive, as a
    // profile's do. Generic is written when false, or when the node had it.
    private static JsonArray ErrorRules(JsonArray? original, IReadOnlyList<ErrorRuleOptions> rules)
    {
        JsonArray written = [];
        foreach (ErrorRuleOptions rule in rules)
        {
            JsonObject node = original?.OfType<JsonObject>()
                .FirstOrDefault(candidate => string.Equals(Text(candidate["name"])?.Trim(), rule.Name.Trim(), StringComparison.OrdinalIgnoreCase))?
                .DeepClone().AsObject() ?? [];
            node["name"] = rule.Name;
            node["patterns"] = new JsonArray([.. rule.Patterns.Select(static pattern => JsonValue.Create(pattern))]);
            if (!rule.Generic || node.ContainsKey("generic")) node["generic"] = rule.Generic;
            written.Add(node);
        }
        return written;
    }

    // The languages start from the object as read, so its unknown keys survive.
    private static JsonObject GroupLanguages(JsonObject? original, GroupLanguageOptions languages)
    {
        JsonObject node = original?.DeepClone().AsObject() ?? [];
        node["en"] = new JsonArray([.. languages.English.Select(static pattern => JsonValue.Create(pattern))]);
        node["fr"] = new JsonArray([.. languages.French.Select(static pattern => JsonValue.Create(pattern))]);
        return node;
    }

    // Each entry starts from the node of the same collection and work item as read, so its unknown
    // keys survive. Signatures and patterns are written when there are some, or when the node had them.
    private static JsonArray KnownIssues(JsonArray? original, IReadOnlyList<KnownIssueOptions> issues)
    {
        JsonArray written = [];
        foreach (KnownIssueOptions issue in issues)
        {
            JsonObject node = original?.OfType<JsonObject>().FirstOrDefault(candidate => IsEntry(candidate, issue))?.DeepClone().AsObject() ?? [];
            node["collectionUrl"] = issue.CollectionUri.AbsoluteUri;
            node["workItem"] = issue.WorkItem;
            if (issue.Signatures.Count > 0 || node.ContainsKey("signatures"))
                node["signatures"] = new JsonArray([.. issue.Signatures.Select(static signature => JsonValue.Create(signature))]);
            if (issue.Patterns.Count > 0 || node.ContainsKey("patterns"))
                node["patterns"] = new JsonArray([.. issue.Patterns.Select(static pattern => JsonValue.Create(pattern))]);
            written.Add(node);
        }
        return written;
    }

    // Whether a node as read is the entry of this collection and work item.
    private static bool IsEntry(JsonObject node, KnownIssueOptions issue)
    {
        if (node["workItem"] is not JsonValue value || !value.TryGetValue(out int workItem) || workItem != issue.WorkItem) return false;
        try
        {
            return Text(node["collectionUrl"]) is { } url && CollectionUrlNormalizer.Normalize(url, CultureInfo.InvariantCulture).CollectionUri.Equals(issue.CollectionUri);
        }
        catch (AdoConfigurationException)
        {
            return false;
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static AdoConfiguration Copy(AdoConfiguration source, Dictionary<string, AdoProfile> profiles, string? defaultProfile) => new()
    {
        SchemaVersion = source.SchemaVersion, DefaultProfile = defaultProfile, Profiles = profiles,
        TestCases = source.TestCases, TestResults = source.TestResults, Reporting = source.Reporting,
        Preserved = source.Preserved,
    };

    private static JsonObject Object(JsonObject root, string name) => root[name]?.AsObject() ?? [];

    private static long Positive(JsonObject root, string name, long fallback, long maximum = long.MaxValue)
    {
        long value = root[name]?.GetValue<long>() ?? fallback;
        return value > 0 && value <= maximum ? value : throw new JsonException(name);
    }

    // Optional profile defaults: absent or null means unset; anything else must be usable.
    private static string? OptionalText(JsonObject node, string name)
    {
        string? value = node[name]?.GetValue<string>();
        return value is null || !string.IsNullOrWhiteSpace(value) ? value : throw new JsonException(name);
    }

    private static int? OptionalId(JsonObject node, string name)
    {
        int? value = node[name]?.GetValue<int>();
        return value is null or > 0 ? value : throw new JsonException(name);
    }

    // A number is a definition ID and a string a definition name, as for -Definition.
    private static BuildDefinitionSelector? OptionalDefinition(JsonObject node, string name) => node[name]?.GetValueKind() switch
    {
        null => null,
        JsonValueKind.Number => BuildDefinitionSelector.FromId(OptionalId(node, name)!.Value),
        JsonValueKind.String => BuildDefinitionSelector.FromName(OptionalText(node, name)!),
        _ => throw new JsonException(name),
    };

    // reporting.errorRules. An error names its place, such as reporting.errorRules[2].patterns[0],
    // because the limits apply to each property.
    private static List<ErrorRuleOptions> ErrorRules(JsonObject reporting, CultureInfo culture, List<string> warnings)
    {
        List<ErrorRuleOptions> rules = [];
        JsonNode? node = reporting["errorRules"];
        if (node is null) return rules;
        if (node is not JsonArray { Count: <= ErrorRuleOptions.MaximumRules } array) throw Invalid("reporting.errorRules", culture);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < array.Count; index++)
        {
            string at = "reporting.errorRules[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (array[index] is not JsonObject rule) throw Invalid(at, culture);
            WarnUnknown(rule, ["name", "patterns", "generic"], at + ".", culture, warnings);
            string? name = Text(rule["name"])?.Trim();
            if (name is not { Length: > 0 and <= ErrorRuleOptions.MaximumNameLength } || !names.Add(name)) throw Invalid(at + ".name", culture);
            if (rule["patterns"] is not JsonArray { Count: > 0 and <= ErrorRuleOptions.MaximumPatterns } patterns) throw Invalid(at + ".patterns", culture);
            List<string> texts = [];
            for (int item = 0; item < patterns.Count; item++)
            {
                string? pattern = Text(patterns[item]);
                if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > ErrorRuleOptions.MaximumPatternLength)
                    throw Invalid(at + ".patterns[" + item.ToString(CultureInfo.InvariantCulture) + "]", culture);
                texts.Add(pattern);
            }
            bool generic = rule["generic"]?.GetValueKind() switch
            {
                null or JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw Invalid(at + ".generic", culture),
            };
            rules.Add(new ErrorRuleOptions { Name = name, Patterns = texts.AsReadOnly(), Generic = generic });
        }
        return rules;
    }

    // reporting.groupLanguages: en and fr, each 1 to 20 patterns of at most 200 characters.
    private static GroupLanguageOptions? GroupLanguages(JsonObject reporting, CultureInfo culture, List<string> warnings)
    {
        JsonNode? node = reporting["groupLanguages"];
        if (node is null) return null;
        if (node is not JsonObject languages) throw Invalid("reporting.groupLanguages", culture);
        WarnUnknown(languages, ["en", "fr"], "reporting.groupLanguages.", culture, warnings);
        return new GroupLanguageOptions
        {
            English = Patterns(languages["en"], "reporting.groupLanguages.en", 1, GroupLanguageOptions.MaximumPatterns, GroupLanguageOptions.MaximumPatternLength, culture),
            French = Patterns(languages["fr"], "reporting.groupLanguages.fr", 1, GroupLanguageOptions.MaximumPatterns, GroupLanguageOptions.MaximumPatternLength, culture),
        };
    }

    // reporting.knownIssues, at most 200 entries. Each names its collection, normalized as a profile's,
    // and its work item, once in that collection, with signatures, patterns or both. A signature of
    // another scheme than this version's warns with its place: it matches no error.
    private static List<KnownIssueOptions> KnownIssues(JsonObject reporting, CultureInfo culture, List<string> warnings)
    {
        List<KnownIssueOptions> issues = [];
        JsonNode? node = reporting["knownIssues"];
        if (node is null) return issues;
        if (node is not JsonArray { Count: <= KnownIssueOptions.MaximumEntries } array) throw Invalid("reporting.knownIssues", culture);
        HashSet<(Uri Collection, int WorkItem)> seen = [];
        for (int index = 0; index < array.Count; index++)
        {
            string at = "reporting.knownIssues[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (array[index] is not JsonObject entry) throw Invalid(at, culture);
            WarnUnknown(entry, ["collectionUrl", "workItem", "signatures", "patterns"], at + ".", culture, warnings);
            string url = at + ".collectionUrl";
            Uri collection;
            try
            {
                collection = CollectionUrlNormalizer.Normalize(Text(entry["collectionUrl"]) ?? throw Invalid(url, culture), culture).CollectionUri;
            }
            catch (AdoConfigurationException error)
            {
                throw Invalid(url, culture, error);
            }
            int workItem = entry["workItem"] is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue(out int id) && id > 0
                ? id : throw Invalid(at + ".workItem", culture);
            if (!seen.Add((collection, workItem))) throw Invalid(at + ".workItem", culture);
            List<string> signatures = [];
            if (entry["signatures"] is { } listed)
            {
                if (listed is not JsonArray { Count: <= KnownIssueOptions.MaximumSignatures } items) throw Invalid(at + ".signatures", culture);
                for (int item = 0; item < items.Count; item++)
                {
                    string place = at + ".signatures[" + item.ToString(CultureInfo.InvariantCulture) + "]";
                    string? signature = Text(items[item])?.Trim().ToLowerInvariant();
                    if (!ErrorSignatureId.TryParse(signature, out int scheme)) throw Invalid(place, culture);
                    if (scheme != ErrorSignatureId.Scheme)
                        warnings.Add(Messages.Get(AdoMessage.OtherSignatureScheme, culture, place, scheme, ErrorSignatureId.Scheme));
                    signatures.Add(signature!);
                }
            }
            List<string> patterns = entry["patterns"] is null ? []
                : Patterns(entry["patterns"], at + ".patterns", 0, KnownIssueOptions.MaximumPatterns, KnownIssueOptions.MaximumPatternLength, culture);
            if (signatures.Count == 0 && patterns.Count == 0) throw Invalid(at, culture);
            issues.Add(new KnownIssueOptions { CollectionUri = collection, WorkItem = workItem, Signatures = signatures.AsReadOnly(), Patterns = patterns.AsReadOnly() });
        }
        return issues;
    }

    // A list of wildcard patterns, each not blank and at most maximumLength long. An error names the
    // list, or the pattern, by its place.
    private static List<string> Patterns(JsonNode? node, string at, int minimum, int maximum, int maximumLength, CultureInfo culture)
    {
        if (node is not JsonArray array || array.Count < minimum || array.Count > maximum) throw Invalid(at, culture);
        List<string> patterns = [];
        for (int item = 0; item < array.Count; item++)
        {
            string? pattern = Text(array[item]);
            if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > maximumLength) throw Invalid(at + "[" + item.ToString(CultureInfo.InvariantCulture) + "]", culture);
            patterns.Add(pattern);
        }
        return patterns;
    }

    private static string? Text(JsonNode? node) => node?.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : null;

    private static AdoConfigurationException Invalid(string path, CultureInfo culture, Exception? inner = null) =>
        new(Messages.Get(AdoMessage.InvalidConfiguration, culture, path), inner);

    private static void SetOrRemove(JsonObject node, string name, JsonNode? value)
    {
        if (value is null) node.Remove(name);
        else node[name] = value;
    }

    private static void WarnUnknown(JsonObject node, string[] known, string prefix, CultureInfo culture, List<string> warnings)
    {
        foreach (string name in node.Select(pair => pair.Key))
            if (!known.Contains(name, StringComparer.Ordinal))
                warnings.Add(Messages.Get(AdoMessage.UnknownConfiguration, culture, prefix + name));
    }
}
