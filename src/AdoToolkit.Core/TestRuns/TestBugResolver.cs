using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text.Json;
using AdoToolkit.Core.Connections;
using AdoToolkit.Core.Http;
using AdoToolkit.Core.WorkItems;

namespace AdoToolkit.Core.TestRuns;

// Reads the bugs of the reported tests in batches: every work item associated with one of a test's
// results, and every work item linked to its Test Case whose type is in the Bug category of its
// project. A bug is open unless its state is in the Completed or Removed category of its project
// and type. Closed bugs are left out of the result; a bug that could not be read is kept, because
// it may be open. Lookup problems become warnings; only authentication, authorization and
// cancellation fail the retrieval.
internal sealed class TestBugResolver
{
    private const string BugCategory = "Microsoft.BugCategory";
    // The tags hold an error signature that a team writes there, and the closing date says whether a
    // known issue was closed before a build was queued (V-45).
    private static readonly string[] Fields = ["System.Id", "System.Title", "System.State", "System.WorkItemType", "System.TeamProject",
        "System.CreatedDate", "System.AssignedTo", "System.Tags", "Microsoft.VSTS.Common.ClosedDate"];
    // Used only when a project's metadata cannot be read: the Bug type name, and the Completed and
    // Removed states of the Bug types of the Agile, Scrum and CMMI processes.
    private static readonly string[] DefaultBugTypes = ["Bug"];
    private static readonly string[] DefaultClosedStates = ["Closed", "Done", "Removed"];
    private readonly AdoConnection connection;
    private readonly AdoHttpPipeline pipeline;
    // Bug types and state categories are cached for the invocation, so piped builds read them once.
    private readonly TestFailureInvocationCache cache;
    private readonly int concurrency;

    internal TestBugResolver(HttpClient client, AdoConnection connection, IAdoLog? log, RequestCounter? counter,
        RequestGate? gate, TestFailureInvocationCache cache, int concurrency)
    {
        this.connection = connection;
        this.cache = cache;
        this.concurrency = concurrency;
        pipeline = new AdoHttpPipeline(client, connection.CollectionUri, TimeSpan.FromSeconds(connection.RequestTimeoutSeconds),
            log, counter: counter, gate: gate);
    }

    // Returns one list per test, in the order given, each ordered by ID and without its closed bugs,
    // and the work items of the known issues, read in the same batches whatever their type, closed
    // ones included, in ID order. A known issue that could not be read is kept without a title.
    internal async Task<(IReadOnlyList<IReadOnlyList<AdoTestBug>> Bugs, IReadOnlyList<AdoTestBug> KnownIssues)> ResolveAsync(
        IReadOnlyList<TestBugReferences> tests, IReadOnlyList<int> knownIssues, int buildId, string project, CultureInfo culture,
        List<AdoDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        int[] knownIds = [.. knownIssues.Where(static id => id > 0).Distinct().Order()];
        int[] candidates = tests.SelectMany(static test => test.Associated.Concat(test.Linked)).Concat(knownIds).Distinct().Order().ToArray();
        if (candidates.Length == 0) return (Compose(tests, new Dictionary<int, BugData>(), new HashSet<int>()), []);
        Dictionary<int, WorkItemDto> read;
        try
        {
            read = await ReadAsync(candidates, culture, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (RunHistoryService.IsRecoverable(error, cancellationToken))
        {
            // Associated IDs stay as links; linked work items cannot be told apart from bugs without their type.
            diagnostics.Add(DiagnosticMessageRenderer.Create(DiagnosticCodes.BugLookupFailed, culture,
                arguments: [buildId.ToString(CultureInfo.InvariantCulture)]));
            return (Compose(tests, tests.SelectMany(static test => test.Associated).Distinct()
                .ToDictionary(id => id, id => BugData.Unresolved(id, project)), new HashSet<int>()),
                [.. knownIds.Select(id => ToBug(BugData.Unresolved(id, project), false, false))]);
        }
        HashSet<string> warned = new(StringComparer.OrdinalIgnoreCase);
        void Degraded(string name)
        {
            if (warned.Add(name))
                diagnostics.Add(DiagnosticMessageRenderer.Create(DiagnosticCodes.BugMetadataUnavailable, culture, arguments: [name]));
        }
        HashSet<int> associated = [.. tests.SelectMany(static test => test.Associated)];
        HashSet<int> linked = [.. tests.SelectMany(static test => test.Linked)];
        HashSet<int> linkedBugs = [];
        // The Bug categories that the first loop needs are read together, in the order that loop
        // first meets their projects; the loop itself then runs against the cache, so its warnings
        // keep their order whatever request finished first.
        string[] owners = [.. candidates.Where(id => linked.Contains(id) && read.ContainsKey(id)).Select(id => Project(read[id]) ?? project)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(owner => !cache.TryGetBugTypes(owner, out _))];
        IReadOnlyList<IReadOnlyList<string>?> readTypes = await OrderedParallel.RunAsync(owners, concurrency,
            (owner, token) => ReadBugTypesAsync(owner, culture, token), cancellationToken).ConfigureAwait(false);
        for (int index = 0; index < owners.Length; index++) cache.AddBugTypes(owners[index], readTypes[index]);
        foreach (int id in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!linked.Contains(id) || !read.TryGetValue(id, out WorkItemDto? item)) continue;
            string owner = Project(item) ?? project;
            cache.TryGetBugTypes(owner, out IReadOnlyList<string>? types);
            if (types is null) Degraded(owner);
            if (Text(item, "System.WorkItemType") is { } type && (types ?? DefaultBugTypes).Contains(type, StringComparer.OrdinalIgnoreCase))
                linkedBugs.Add(id);
        }
        // The state lists that the second loop needs, read together in the same way.
        HashSet<int> knownSet = [.. knownIds];
        List<(string Owner, string Type)> stateKeys = [];
        HashSet<string> seenKeys = new(StringComparer.OrdinalIgnoreCase);
        foreach (int id in candidates)
        {
            if ((!associated.Contains(id) && !linkedBugs.Contains(id) && !knownSet.Contains(id)) || !read.TryGetValue(id, out WorkItemDto? item)) continue;
            string owner = Project(item) ?? project;
            if (Text(item, "System.State") is null || Text(item, "System.WorkItemType") is not { } type || !RequestBuilder.IsPathSegment(type)) continue;
            if (!cache.TryGetStates(owner, type, out _) && seenKeys.Add(owner + "\u001f" + type)) stateKeys.Add((owner, type));
        }
        IReadOnlyList<IReadOnlyDictionary<string, string>?> readStates = await OrderedParallel.RunAsync(stateKeys, concurrency,
            (key, token) => ReadStatesAsync(key.Owner, key.Type, culture, token), cancellationToken).ConfigureAwait(false);
        for (int index = 0; index < stateKeys.Count; index++) cache.AddStates(stateKeys[index].Owner, stateKeys[index].Type, readStates[index]);
        Dictionary<int, BugData> bugs = [];
        foreach (int id in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool isBug = associated.Contains(id) || linkedBugs.Contains(id);
            if (!isBug && !knownSet.Contains(id)) continue;
            if (!read.TryGetValue(id, out WorkItemDto? item))
            {
                // A known issue that no test refers to keeps its link without a diagnostic of a bug.
                if (isBug)
                    diagnostics.Add(DiagnosticMessageRenderer.Create(DiagnosticCodes.UnresolvedBug, culture, id,
                        [id.ToString(CultureInfo.InvariantCulture)]));
                bugs[id] = BugData.Unresolved(id, project);
                continue;
            }
            string? reported = Project(item);
            string owner = reported ?? project;
            string? state = Text(item, "System.State"), type = Text(item, "System.WorkItemType"), category = null;
            // A type name is a route segment too; one that cannot be requested keeps the default states.
            if (state is not null && type is not null)
            {
                IReadOnlyDictionary<string, string>? known = null;
                if (RequestBuilder.IsPathSegment(type)) cache.TryGetStates(owner, type, out known);
                if (known is null || !known.TryGetValue(state, out category)) Degraded(owner);
            }
            bugs[id] = new BugData(id, Text(item, "System.Title"), state, type, owner, reported, category, IsOpen(state, category), true,
                WorkItemFieldValues.Date(item.Fields, "System.CreatedDate"), WorkItemFieldValues.Identity(item.Fields, "System.AssignedTo"),
                Tags(Text(item, "System.Tags")), WorkItemFieldValues.Date(item.Fields, "Microsoft.VSTS.Common.ClosedDate"));
        }
        return (Compose(tests, bugs, linkedBugs), [.. knownIds.Select(id => ToBug(bugs[id], false, false))]);
    }

    // System.Tags holds the tags separated by semicolons.
    private static string[] Tags(string? text) =>
        text is null ? [] : [.. text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase)];

    // Open unless the category is Completed or Removed; without a category, unless the state has a default closed name.
    private static bool? IsOpen(string? state, string? category) => state is null ? null
        : category is not null
            ? !string.Equals(category, "Completed", StringComparison.OrdinalIgnoreCase) && !string.Equals(category, "Removed", StringComparison.OrdinalIgnoreCase)
            : !DefaultClosedStates.Contains(state, StringComparer.OrdinalIgnoreCase);

    private ReadOnlyCollection<IReadOnlyList<AdoTestBug>> Compose(IReadOnlyList<TestBugReferences> tests, IReadOnlyDictionary<int, BugData> bugs,
        IReadOnlySet<int> linkedBugs)
    {
        List<IReadOnlyList<AdoTestBug>> result = [];
        foreach (TestBugReferences test in tests)
        {
            SortedSet<int> ids = [.. test.Associated, .. test.Linked.Where(linkedBugs.Contains)];
            // IsOpen is false only for a bug that was read and is closed; null means it could not be read.
            result.Add(Array.AsReadOnly(ids.Where(bugs.ContainsKey).Select(id => bugs[id]).Where(static bug => bug.IsOpen != false)
                .Select(bug => ToBug(bug, test.Associated.Contains(bug.Id), test.Linked.Contains(bug.Id))).ToArray()));
        }
        return result.AsReadOnly();
    }

    private AdoTestBug ToBug(BugData bug, bool associated, bool linked) => new()
    {
        Id = bug.Id, Title = bug.Title, State = bug.State, WorkItemType = bug.Type, TeamProject = bug.TeamProject,
        StateCategory = bug.Category, IsOpen = bug.IsOpen, IsResolved = bug.IsResolved,
        CreatedDate = bug.CreatedDate, AssignedTo = bug.AssignedTo, Tags = bug.Tags ?? [], ClosedDate = bug.ClosedDate,
        IsAssociatedWithResult = associated, IsLinkedToTestCase = linked,
        WebUrl = AdoWebLinks.WorkItem(connection.CollectionUri, bug.Project, bug.Id),
    };

    // The batch reader rejects duplicate and unrequested IDs, so the result is keyed safely.
    private async Task<Dictionary<int, WorkItemDto>> ReadAsync(int[] ids, CultureInfo culture, CancellationToken cancellationToken) =>
        (await WorkItemBatchReader.ReadAsync(pipeline, ids, Fields, false, culture, cancellationToken).ConfigureAwait(false))
            .ToDictionary(static item => item.Id);

    // The Bug category of one project; null when it could not be read. The caller caches the result.
    private async Task<IReadOnlyList<string>?> ReadBugTypesAsync(string project, CultureInfo culture, CancellationToken cancellationToken)
    {
        try
        {
            return await WorkItemTypeCategories.ReadAsync(pipeline, project, BugCategory, culture, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (RunHistoryService.IsRecoverable(error, cancellationToken))
        {
            return null;
        }
    }

    // State name to state category for one work item type of one project; null when it could not be
    // read. The caller caches the result.
    private async Task<IReadOnlyDictionary<string, string>?> ReadStatesAsync(string project, string type, CultureInfo culture,
        CancellationToken cancellationToken)
    {
        try
        {
            return await pipeline.ExecuteAsync(EndpointRegistry.WorkItemTypeStates,
                new Dictionary<string, string> { ["project"] = project, ["type"] = type }, null, null, culture,
                async (response, token) =>
                {
                    try
                    {
                        WorkItemTypeStatePageDto? page = await ResponseJson.DeserializeAsync(response, AdoJsonContext.Default.WorkItemTypeStatePageDto,
                            EndpointRegistry.WorkItemTypeStates, culture, token).ConfigureAwait(false);
                        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
                        foreach (WorkItemTypeStateDto value in page?.Value ?? throw new JsonException())
                            if (value?.Name is { Length: > 0 } name && value.Category is { Length: > 0 } category) map.TryAdd(name, category);
                        return (IReadOnlyDictionary<string, string>)map;
                    }
                    catch (JsonException error)
                    {
                        throw new AdoResponseFormatException(Messages.Get(AdoMessage.ResponseFormat, culture), error)
                        { Operation = EndpointRegistry.WorkItemTypeStates.Name };
                    }
                }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (RunHistoryService.IsRecoverable(error, cancellationToken))
        {
            return null;
        }
    }

    private static string? Text(WorkItemDto item, string name) => item.Fields is null ? null : TestCaseLinkResolver.Text(item.Fields, name);

    // The project a work item reports, when it can name a request route or link; otherwise the
    // caller falls back to the build's project.
    private static string? Project(WorkItemDto item) =>
        Text(item, "System.TeamProject") is { } value && RequestBuilder.IsPathSegment(value) ? value : null;

    // Project is used for requests and links; TeamProject is what a resolved bug reported, if usable.
    private sealed record BugData(int Id, string? Title, string? State, string? Type, string Project, string? TeamProject, string? Category,
        bool? IsOpen, bool IsResolved, DateTimeOffset? CreatedDate = null, AdoIdentityRef? AssignedTo = null, IReadOnlyList<string>? Tags = null,
        DateTimeOffset? ClosedDate = null)
    {
        internal static BugData Unresolved(int id, string project) => new(id, null, null, null, project, null, null, null, false);
    }
}
