# Pipeline failure triage and failed-test reports

Find out why a build failed, save the relevant logs, and produce an interactive
report of its failed tests and the bugs that track them. The examples assume that you
are [connected](getting-started.md#connect).

If you already have a build ID, [Export a report from a build ID](build-report.md) is
the shortest path to the HTML report.

## Find builds

```powershell
Get-AdoBuildDefinition -Name 'Web*'
Get-AdoBuild -Definition 'Web CI' -Branch main -Top 10
$build = Get-AdoBuild -Definition 42 -Branch main -Latest -Result Failed   # used below
```

- `-Definition` takes an integer ID or an exact name. A name that matches no
  definition, or several, is an error. Use the ID in that case.
- `main` becomes `refs/heads/main`. Full `refs/...` names are used as given.
- `-Latest` returns the most recently finished build. It defaults `-Status` to
  `Completed`.
- A profile with `defaultBuildDefinition` and `defaultBranch` supplies `-Definition` and
  `-Branch` when you leave them out, so `Get-AdoBuild -Latest -Result Failed` is enough.
  See [Profiles](configuration.md#profiles).

## See what failed

```powershell
$build | Get-AdoBuildFailure | Format-List Path, Result, ErrorIssues, LogId, LogLineCount
$build | Get-AdoBuildTimeline               # the full record tree, parents first
```

`Get-AdoBuildFailure` returns the deepest failed timeline records, such as tasks,
from the latest attempt of each record. If the build was canceled, it also returns
the deepest canceled records. `Path` shows the stage › job › task chain. Add
`-IncludeWarnings` to also get records that succeeded with issues.

## Save logs

```powershell
[void](New-Item -ItemType Directory -Path .\triage -Force)
$build | Get-AdoBuildFailure | Save-AdoBuildLog -Tail 200 -Path .\triage
```

- Each log is saved as `Build-<id>-Log-<logId>.txt`, byte for byte. An existing
  file is replaced.
- `-Tail` keeps only the last lines. Omit it for the full log. The line range it requests
  is not confirmed on Azure DevOps Server 2020 (V-14). `-Path` must be an existing
  directory and defaults to your Downloads folder.
- A failure without a log writes an error for that record, and the pipeline
  continues.
- A download fails after 10 minutes in total or 60 seconds without data.

## Report failed and flaky tests

```powershell
$build | Get-AdoTestRun                      # test runs of the build, in attempt order
$set = $build | Get-AdoBuildTestFailure -HistoryCount 15
$set.Failures | Where-Object Classification -eq Flaky | Select-Object ShortName, Attempts
$set | Export-AdoBuildTestFailure -Open
```

To report the latest completed build of a definition in one step, name the
definition instead of piping a build. `-Branch` and `-Result` narrow the choice as
they do for `Get-AdoBuild -Latest`:

```powershell
Get-AdoBuildTestFailure -Definition 'Web CI' -Branch main -Result Failed |
    Export-AdoBuildTestFailure -Path .\reports\nightly -Open
```

With a default build definition and branch in the profile, `Get-AdoBuildTestFailure`
without a build ID or `-Definition` reports the latest completed build of that
definition and branch.

`Get-AdoTestRun` shows each run's `TotalTests`. Azure DevOps Server 2020 also returns
the run totals `PassedTests`, `NotApplicableTests`, `UnanalyzedTests` and
`IncompleteTests`. These are the server's own categories, not result outcomes:
`UnanalyzedTests` counts results that did not pass and have not been analyzed yet.
`OutcomeCounts` is filled only when the server sends per-outcome statistics.

`Get-AdoBuildTestFailure` reports every test that failed in at least one attempt:

| Classification | Meaning |
| --- | --- |
| `Failed` | The last attempt did not pass, in at least one stage, job or named test run |
| `Flaky` | The test failed, then passed on a later attempt, in every stage, job or named test run |

When the test runs carry different stage, job or run names, attempts are grouped by them, so
a test that fails in every French attempt stays `Failed` even if an English retry passes
last. A run whose name only adds the job retry suffix, such as `UI tests (attempt 2)` on
job attempt 2, stays in the group of the run it retries. The names and the suffix are not
confirmed on Azure DevOps Server 2020 (V-19).

Each failure keeps all its attempts, with error messages, stack traces,
attachment metadata, any linked Test Case and its bugs. The attachment metadata costs one
request per failed result and one more per sub-result, such as a rerun attempt; add
`-SkipAttachments` to leave it out when you do not need the attachments. The set then has `AttachmentsListed` set to
`$false`, its report says that the attachments were not listed, and its export downloads
nothing and needs no connection. Run history covers the current build
and earlier builds of the same definition. It uses 10 builds on the same branch by
default. Change that with `-HistoryCount` (1–50) and `-HistoryScope AllBranches`.
A result set with problems, such as more failing tests than the configured maximum,
has `Status` set to `Partial` and details in `Diagnostics`.

### Bugs

Each reported test lists its open bugs in `Bugs`, ordered by ID: every open work item
associated with one of its test results, and every open work item linked to its Test Case,
by any link type, whose type is in the project's Bug category. Closed bugs are left out:
they no longer explain a failure. `HasOpenBug` is `$true` when at least one bug is open.
The Bug category, state category and Test Case link requests are not confirmed on Azure
DevOps Server 2020 (V-30).

```powershell
$set.Failures | Format-Table Ordinal, ShortName, HasOpenBug
$set.Failures | Where-Object HasOpenBug -eq $false            # failures that no open bug tracks
$set.Failures[0].Bugs                                         # Id, IsOpen, State, WorkItemType, Title
$set.Failures[0].Bugs |
    Format-Table Id, State, CreatedDate,
        @{ Name = 'AssignedTo'; Expression = { $_.AssignedTo.DisplayName } }
```

A bug is open unless its state is in the Completed or Removed state category of its
project and type, so a `Resolved` bug is still open and stays in the list. Each bug also
has `StateCategory`, `TeamProject`, `WebUrl`, and `IsAssociatedWithResult` and
`IsLinkedToTestCase`, which say where it was found. `IsOpen` is `True`, or empty for a bug
that could not be read; such a bug stays in the list because it may be open.

`CreatedDate` is the day the bug was filed, in UTC, and `AssignedTo` is who has it, as an
identity with `DisplayName`, `UniqueName` and `Id`. Neither joins the default table, which
keeps its width for `Title`; select them as above. `AssignedTo` is empty both when nobody is
assigned and when the bug could not be read, and `CreatedDate` is empty when the bug could not
be read or the server did not send the field; `IsOpen` tells the two apart, because it is
empty only for a work item that could not be read. Whether Server 2020 returns
`System.CreatedDate` and `System.AssignedTo` in a work item batch field projection, and which
shape the identity takes there, is not confirmed (V-37); both properties simply stay empty if
they do not come back. `Tags` lists the bug's tags, and `ClosedDate` is the day it was closed,
in UTC, empty while it is open, when its process does not set the field, and when it could not
be read; neither joins the default table, and both stay empty when the server does not return
the field, which is not confirmed either (V-45). An attempt's
`AssociatedBugIds` is still the server's own list and can name a closed bug. The lookup
reports recoverable lookup problems as warnings. Authentication, authorization and
cancellation still stop the retrieval:

| Warning | What happened |
| --- | --- |
| `BugMetadataUnavailable` | The Bug category or state categories of a project could not be read. Only the type named `Bug` counts, and bugs in the states `Closed`, `Done` and `Removed` count as closed and are left out of `Bugs`; a known issue in one of those states is kept with `IsOpen` `False` |
| `UnresolvedBug` | A bug of a test result could not be read. It keeps its ID and link; `IsOpen` is empty |
| `BugLookupFailed` | No bug could be read. The bug IDs of the test results and the known issues stay as links; linked work items can't be told apart from bugs, so they are left out |

#### Known issues

`KnownIssues` holds the work items that the entries of `reporting.knownIssues` name for the
collection of the connection, as [Known issues](configuration.md#known-issues) describes, read
in the same batches as the bugs, in ID order. They are read for every build, even one without
a failed test, and closed ones stay: a known issue that was fixed is still worth naming.
Their type and project can be any, which is not confirmed at work (V-45). `IsOpen` is `False`
for a closed one, and `IsAssociatedWithResult` and `IsLinkedToTestCase` are `False`. A work
item that could not be read keeps its ID and link, with an empty `IsOpen`, and adds no warning
unless it is also a bug of a test. The cmdlet's help topic,
[Get-AdoBuildTestFailure](../commands/en-US/Get-AdoBuildTestFailure.md), lists every property.

```powershell
$set.KnownIssues | Format-Table Id, IsOpen, State, ClosedDate, Title
```

### The HTML report

`Export-AdoBuildTestFailure` writes one dark HTML report per build, by default to your
Downloads folder as `Build-<id>-TestFailures.html`. Its views are an overview table with
cards that sum up the build, the run history with the build's runs, one card per test with
every attempt, the same rows grouped by error, the open bugs with the tests linked to each,
and diagnostics when something could not be retrieved. Grouped by error, every error of every
failed attempt is a group: a test is listed under its primary error and greyed under its other
errors, the English and French wordings of one error make one group when one test failed with
both at the same place or a rule names them, and generic errors, such
as a server that does not respond, come after the others under a heading of their own;
`reporting.errorRules` names more of them (see [Error rules](configuration.md#error-rules)).
In the overview and by-error tables,
a test with an open bug shows the lowest-numbered one as a red chip in its **Open bugs**
column, each card lists the test's open bugs, and **Without an open bug** shows only the
tests that still need one; the overview's cards and the last group of the Open bugs view
list them too. A bug filed at or after the build's queue time carries **✦** on its chip, in a
lighter red, wherever the chip appears; the Open bugs view counts those bugs above its table,
and each bug read whole shows the day it was filed and its assignee, or **Unassigned**, on its
line and in the card, where the report's search can reach the name. The marker claims only
that the bug was opened after the build was queued: see
[the report guide](build-report.md#reading-the-report) for what it does and does not say. Flaky
tests are left out unless you add `-IncludeFlaky`. Times are shown in the time zone of the
computer that exported the report. The command returns the report as a `FileInfo` and
shows its `file:///` address in the console, like `Write-Host`; `-InformationAction Ignore`
hides it.

The report is complete even when scripts are blocked. A small built-in script adds views,
search, filtering, keyboard navigation (`/`, `j`, `k`, `o`) and copying of names, messages
and stack traces.

Only JSON and text attachments are downloaded, into a `<report name>.files-<UTC timestamp>`
folder beside the report: by default the small ones, up to 256 KiB, of every test run that
started within the last 7 days, and the larger ones of the build's latest test run.
Every attachment of a run inside that window is listed with its name and size, and the name
links to the file in Azure DevOps: the browser downloads it with your Windows sign-in (not
confirmed under the work browser policy, V-27).
PNG, HTML and other attachments are never downloaded by the export. A file that fails its
content check is saved as `.bin` and linked without a preview. Size limits and failed
downloads produce warnings.
See [Configuration](configuration.md#settings) for the limits.

| Option | Effect |
| --- | --- |
| `-SkipAttachments` | Downloads nothing; attachments are only listed |
| `-AllRunAttachments` | Also downloads the larger JSON and text files of every run inside the attachment window |
| `-AttachmentWindowDays` | Days, 1–365, in which a run must have started for its attachments to appear. Default 7 |
| `-IncludeFlaky` | Includes flaky tests; by default they are only counted in the header, although a test left out can still be the one that joined two wordings of an error |
| `-Path` | Directory, or an `.html` file path when one build is exported. A missing directory is created when the report is written |
| `-Format Csv` | Writes one flat CSV file per build instead of the report and downloads nothing. `-Path` must then name an existing directory or, for a single build, a `.csv` file in one. See [A CSV file for a spreadsheet](build-report.md#a-csv-file-for-a-spreadsheet) |
| `-Culture` | Report language, for example `fr-CA` |
| `-NoClobber` | Refuses to replace an existing report |
| `-Open` | Opens the report when it is written. A report that cannot be opened produces a warning and is still returned |
| `-WhatIf` | Names the report and attachment folder without downloading or writing |

[Export a report from a build ID](build-report.md) walks through the views, search and
attachment rules in detail.

An existing report is replaced only after the new attachments are downloaded and
the new report is validated. If the export fails before that point, the previous
report and folder are unchanged. Older attachment folders of the same report are
removed after the replacement.

Reports, logs and attachments can contain server names, test output and other
internal data. Handle them like any other work data.

### Triage by error

`Get-AdoBuildTestError` lists the errors of a set as objects, in the order of the report's By
error view, then the errors of earlier builds that the build is known to be without. It sends
no request: it reads the set from `Get-AdoBuildTestFailure` and the configuration file, whose
`reporting.errorRules`, `reporting.groupLanguages` and `reporting.knownIssues` it applies as the
report does.

```powershell
$set = Get-AdoBuildTestFailure -BuildId 401
$errors = $set | Get-AdoBuildTestError
$errors                                        # Trend, KnownIssueStatus, KnownIssues, counts, message line
$errors | Where-Object { $_.KnownIssueStatus -eq 'None' -and $_.PrimaryTestCount -gt 0 } |
    Format-List Signatures, Trend, Tests, Message
$errors | Where-Object Trend -EQ 'Fixed' |
    Select-Object Signature, LastSeenBuild, @{ Name = 'KnownIssues'; Expression = { $_.KnownIssues.Id } }
```

The table shows the line of each message that names the error: after MSTest's
`Test method … threw exception:`, the exception's line. An error of earlier builds has a
`PrimaryTestCount` of 0, since no test of this build has it, which the second command uses to
keep to the errors that a test of this build has as its primary error. A triage of one build then reads in three passes:

1. **Errors without a known issue** need a bug. Put the error's `Signatures` in the title or
   the tags of an open bug linked to the Test Case of one of its tests, which names the error in
   the builds where that test fails, or add an entry to `reporting.knownIssues` with them, which
   names it in every build whatever the state of its work item, as
   [Known issues](configuration.md#known-issues) describes. Either holds as long as the error's
   wording does not change.
2. **New** and **Flaky** errors say whether a change broke something or an environment is
   unstable; **StillFailing** errors with a known issue whose state is closed deserve a look at
   that work item. `History` gives each build of the history with how many tests had the error,
   so a generic error that is always there still shows whether it grows.
3. **Fixed** errors, with their known issues, are the work items to close or to check.

The trend rests on the error messages and the frames that the result listings of the earlier
builds gave, which are not confirmed on Azure DevOps Server 2020 (V-39, V-44); a build that says
nothing of an error does not count. [Known issues and
trend](build-report.md#known-issues-and-trend) gives every rule, and the help topic,
[Get-AdoBuildTestError](../commands/en-US/Get-AdoBuildTestError.md), every property.

### When a response cannot be read

If the server returns data in an unexpected shape, the error names the request and
the location in the response, for example:

```text
The server response has an invalid format. Operation: TestResultsList. JSON path: $.value[0].testRun.id.
```

The location contains only field names and positions, never response values, so
you can share it when reporting the problem.

Full help: [Get-AdoBuildDefinition](../commands/en-US/Get-AdoBuildDefinition.md),
[Get-AdoBuild](../commands/en-US/Get-AdoBuild.md),
[Get-AdoBuildTimeline](../commands/en-US/Get-AdoBuildTimeline.md),
[Get-AdoBuildFailure](../commands/en-US/Get-AdoBuildFailure.md),
[Save-AdoBuildLog](../commands/en-US/Save-AdoBuildLog.md),
[Get-AdoTestRun](../commands/en-US/Get-AdoTestRun.md),
[Get-AdoBuildTestFailure](../commands/en-US/Get-AdoBuildTestFailure.md),
[Export-AdoBuildTestFailure](../commands/en-US/Export-AdoBuildTestFailure.md),
[Get-AdoBuildTestError](../commands/en-US/Get-AdoBuildTestError.md).
