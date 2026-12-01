# AdoToolkit 0.13.0 release notes

> error triage in the failed-test report: a classifier that no longer splits or merges causes, an error signature that stays the same from build to build, the known issue and the trend of each error, `Get-AdoBuildTestError`, and V-44 to V-46

Prepared on 2026-11-30 from the branch `0.13.0`, which starts at `b25db23`, the commit of AdoToolkit 0.12.5 on `main`. 0.13.0 makes By error a view to triage by, as the [0.13.0 plan](archive/plans/0.13.0-error-triage.md) describes: at work, environment failures that no built-in rule caught formed the largest specific groups, one cause split into several groups, and unrelated causes merged into one. On a synthetic corpus of 72 failed attempts the classifier now makes the 45 groups a reader wants, where 0.12.5 made 53, with 13 causes split, 12 groups holding several causes and 16 generic errors missed; and each error has a signature that stays the same from build to build, names the work item that tracks it or says it has none, and says whether it is new, still failing, flaky across builds or fixed over the builds of the history. The developer's decisions set the scope: a bug belongs to a test through its link to the Test Case; the trend covers the 10 builds that history already reads; the environment failures caught are those of test setup, of the network and HTTP, and of database connections; and since only the application's text is French in the French stage, the English and French groups can be declared by name rather than told by MSTest's text. Nothing in it was run against the work server: V-44 to V-46 are new and pending, and V-39 to V-43 are still open. The release session took about 10 minutes from the request to the finishing script, the archiving of the plan included, with the release check run once, in about two minutes. The first push of the tag published nothing: the release job's locked restore failed on NuGet audit errors NU1902 and NU1903 for `System.Security.Cryptography.Pkcs` 10.0.5, which `System.Management.Automation` 7.6.6 brings and which GHSA-846f-f764-76mx and GHSA-2fmv-rv2c-59x7 affect, and the pull request check failed before it, when GitHub refused its download of actionlint with error 618 `jwt:expired`. The local check had not caught the audit errors, since its restore had nothing to do; `dotnet restore AdoToolkit.slnx --locked-mode --force` failed the same way. The compile-time pin under Internal changes fixed it, and the release check ran again on the fixed tree.

## What changed

### Error classifier

`ErrorCorpusTests` runs the classifier over `tests/Fixtures/Errors/triage-corpus.json`, 72
synthetic failed attempts, each with the group a reader wants:

| Classifier | Groups | Causes split | Groups holding several causes | Generic errors missed |
| --- | --- | --- | --- | --- |
| 0.12.5 | 53 | 13 | 12 | 16 |
| 0.13.0 | 45 | 0 | 0 | 0 |

- **Read through.** A setup or cleanup failure of MSTest or NUnit is read by the error it wraps,
  with the method that failed in Values. An exception that only holds others,
  `AggregateException`, `TargetInvocationException`, `An error occurred while sending the
  request.` and the lists of failures of NUnit and xUnit, is read by the first error it holds. An
  MSTest `Assert.AreEqual` whose values span lines is read by its whole expected value.
- **Rules** are tried on every inner exception and on the call-log entry that a Playwright call
  waited for. The built-in rules are tried in this order: WebDriver session failed, then the four
  new generic rules, Database unavailable, Secure connection failed, Network timeout and
  Connection reset, then the other five of 0.12.5.
- **Keys.** The space before a type's colon no longer counts; a hexadecimal ID after an
  underscore, a drive path with forward slashes and a time with AM or PM are values. An assertion
  whose expected value says nothing, and twelve more default messages of .NET, are told apart by
  where the test failed.
- **Languages.** `reporting.groupLanguages` names the English and the French groups by their
  stage, job, job instance or run names, so that one test's two wordings of one error pair even
  when MSTest writes English in both stages.

### Error signature

- Each error has a signature, `e1-` and 16 hexadecimal digits: the scheme, then the start of the
  SHA-256 of what identifies the wording. It holds no message text, so it can be pasted into a
  bug.
- It stays the same from build to build: a configured rule counts by its name ignoring case, not
  by its place in the list, and a frame by the method that declares it, whatever names the
  compiler gave its state machines, lambdas and local functions.
- An error with two wordings has two signatures, and the report, the CSV file and
  `Get-AdoBuildTestError` show them all. `tests/Fixtures/Errors/signature-vectors.json` pins
  them: a change that moves one raises the scheme and is a public contract change.

### Known issues

| A group says | When |
| --- | --- |
| **Known issue #n**, with the work item's state | An entry of `reporting.knownIssues` for the set's collection names the error by a signature or a pattern, or one of its signatures is in the title or the tags of a bug that the set holds. **Closed before this build** shows when the work item's closing date precedes the build's queue time |
| **Tracked by #n (k of m tests)** | Neither of those, but open bugs are linked to the Test Cases or the results of its tests; `m` counts the tests whose primary error it is |
| **No known issue** | None of these |

`Get-AdoBuildTestFailure` reads the work items of `reporting.knownIssues` for the connection's
collection with the bugs, closed ones included. The toolkit writes nothing to
a work item.

### Trend

- Over the builds of the history, 10 by default and up to 50 with `-HistoryCount`, from the error
  messages and, new, the stack traces that the result listing gives, with no request more. An
  error is **New**, **Still failing**, **Flaky across builds**, **Fixed** or **Trend unknown**.
- Absence needs evidence: an error is absent from a build only when each of its tests that ran
  there passed or failed with other messages listed whole. A message cut at 4,000 characters, a
  test rerun inside its task, or a test past `testResults.maximumReportedFailures` leaves that
  build unknown, so an active error is not listed as fixed.

### Where it shows

- **Report, By error:** each heading ends with the error's trend and known issue; every error has
  a row of facts with its signatures, the build where it was first seen, its tests per build and,
  for a group of two tests or more, its most common values. **Fixed errors** follows the generic
  errors, and the Overview gains an Error trend card.
- **CSV file:** `Error signature`, `Known issues` and `Error trend` of the test's primary error,
  after `Distinct errors`.
- **`Get-AdoBuildTestError`,** the 24th cmdlet, lists the errors of a set as objects, then those
  of earlier builds that the build is without, and sends no request. It reads the configuration
  when it runs, so a map entry added since the set was gathered names its error, as a link.

### Pipeline triage and reliability

- Review findings of the product, fixed with their regression tests: R-4 to R-10 and R-16 under
  [Bug fixes](#bug-fixes). Among them, `Get-AdoBuildFailure -IncludeWarnings` keeps a failed job
  above a task that succeeded with issues, `Save-AdoBuildLog` reads a piped timeline record's log
  from the project of its build, a connection lost before the status line is retried, and
  `Update-AdoToolkit` retries a folder that a scanner holds open.

### Internal changes

- `tests/Live/Probes.Live.ps1` gains V-44, whether a result listing without details carries each failed result's trace with the first frame of the test's own code, and V-45, whether a work item batch returns `System.Tags` and `Microsoft.VSTS.Common.ClosedDate` for work items of any type and project, each with counts only.
- The V-14 live check walks the definitions and builds lists to their end, so that it can pass on a project with more than 50 builds.
- A test-runs request that fails in `tests/Live/Probes.Live.ps1` fails only the probes that read the runs, not V-28 and V-36.
- The French terminology test also catches a colon written right after a placeholder or a digit, without the no-break space before it.
- The read-only guard of the review subagents refuses a `git diff` that names a path outside the working tree, which Git reads as `--no-index` and which would print any file.
- The Git guard of every session blocks a Git write after the shell word `else`, as it does after `then` and `elif`.
- Claude Code may neither read nor edit any `.env*` file, and Git ignores every one of them, as discovery already hid them.
- The plans of 0.11.5, 0.12.0, 0.12.5 and 0.13.0 are archived, so the link of the archived 0.11.5 release notes to their plan resolves, and no code comment cites the design number of a plan any more.
- The `powershell-lint` stage names the user's and the shared PowerShell 7 module folders for its analyzer process, so a call to a build module is still validated under PowerShell 7.7.
- `src/AdoToolkit.PowerShell/AdoToolkit.PowerShell.csproj` references `System.Security.Cryptography.Pkcs` 10.0.15, compile-time only as `System.Management.Automation` is, in place of the 10.0.5 that `System.Management.Automation` 7.6.6 brings: GHSA-846f-f764-76mx (high) and GHSA-2fmv-rv2c-59x7 (moderate), two denial-of-service flaws of .NET fixed in 10.0.13, made NuGet audit fail the restore. The packaged module holds no file of either package. The pin in `Directory.Packages.props` can go once `System.Management.Automation` moves to 7.6.8 or later.

### Visible changes for 0.12.5 users

- In By error, an error without identifying text, such as an `Assert.IsTrue` without a message, thrown in a method and in a lambda or local function written in it, is now one group.
- With the languages declared, the English and French wordings of one assertion that one test failed with at the same place are one group, even when MSTest's own text is English in both stages.
- MSTest's initialization and cleanup failures, in English and French, and NUnit's `SetUp :`, `TearDown :` and `OneTimeSetUp:` are read by the error they name; the setup method is a value, and the wrapping text shows after the error's line. One error in two setups is no longer two groups.
- A refused connection or an unknown host behind `An error occurred while sending the request.` is now a generic error, and a configured rule such as `waiting for Locator("#submit")` can take one element out of Playwright timeout.
- AggregateException, TargetInvocationException and HttpRequestException with their default text, NUnit's list of failures and xUnit's Assert.Multiple failure no longer join unrelated errors in one group: each is grouped by its first inner exception or entry, with the holding text after it.
- Two comparisons of different JSON bodies are no longer one group, and one comparison whose actual value spans lines is no longer split by that value's first line.
- Selenium's "An unknown exception was encountered sending an HTTP request to the remote WebDriver server" is now WebDriver session failed, even when its cause is a refused connection.
- A connection or request that timed out, a connection that the other side closed, a TLS failure and a SQL Server database that cannot be reached are listed under Generic errors.
- `Order ord_8f3a2b1c was not found` and `Order ord_c41d9e07 was not found` are one group, and so are an NUnit message and an MSTest message that differ only by the space before the colon after the type.
- Every `Assert.AreEqual failed. Expected:<True>` of a build is no longer one group, and a status check expecting `<200>` no longer joins a count check expecting `<3>`.
- Unrelated tests that hit one of these messages at different places are no longer one group.
- In By error, each error's heading ends with its trend and its known issue, and every error has a row of facts with its signature, the build where it was first seen and its tests per build; a group of two tests or more also shows its most common values.
- By error ends with **Fixed errors**, the errors of earlier builds that this build is without, and the Overview has an Error trend card when the history holds an earlier build.
- The CSV file of `Export-AdoBuildTestFailure -Format Csv` has three more columns at its end: `Error signature`, `Known issues` and `Error trend`.
- `Get-AdoBuildTestError` is new: the errors of a set as `AdoBuildTestError` objects, whose default table shows each error's trend, known issues, counts and message.
- The set of `Get-AdoBuildTestFailure` has `KnownIssues`, and each of its bugs `Tags` and `ClosedDate`.
- With `-IncludeWarnings`, a failed record stays in the output when a record below it only succeeded with issues.
- `AdoTimelineRecord` has `TeamProject`, which `Save-AdoBuildLog` binds from the pipeline.

### Public contract changes

- Configuration file: `reporting.groupLanguages`, with `en` and `fr`, each 1 to 20 patterns of at most 200 characters.
- Configuration file: `reporting.knownIssues`, at most 200 entries, each with a required `collectionUrl` and `workItem`, at most 50 `signatures` and at most 20 `patterns`, one of the two at least; a signature of another scheme warns with its place.
- Behavior: By error groups a setup or cleanup failure with the same error elsewhere; the CSV columns `Primary error`, `Error kind` and `Error rule` follow, and a setup failure that a built-in rule names becomes a generic error.
- Behavior: a rule, built in or configured, also matches an inner exception after ` ---> ` inside a line or on a line that starts with `--->`, `---->` or `----`, and a Playwright call-log target, so more errors are generic.
- Behavior: By error groups such an error by the first error it holds, found within ten lines; without one there, as before.
- Behavior: an MSTest 2 or 3 `Assert.AreEqual` of several lines is keyed by its whole expected value and the test's message; an expected value that ends more than ten lines on is told apart by the frame of the test's own code.
- CSV: some errors move from `ConnectionRefused` to `WebDriverSession` in `Error rule`.
- CSV: `Error rule` can hold `NetworkTimeout`, `ConnectionReset`, `TlsFailure` and `DatabaseUnavailable`.
- Behavior: By error joins errors that differed only by those values or that spacing.
- Behavior: such an assertion without a message of the test's own is keyed by its written call or by the test's own frame, not by its expected value.
- Behavior: twelve more default texts of .NET are keyed by their type, their text and the test's own frame.
- §15.9 step 3: the result listing reads a tenth field, `stackTrace`, as leniently as `errorMessage`; of it, history keeps the first frame of the test's own code, at most five distinct frames per error start (V-44).
- Output types: `AdoBuildTestFailureSet.KnownIssues`, `AdoTestBug.Tags` and `AdoTestBug.ClosedDate`; the bug read asks for `System.Tags` and `Microsoft.VSTS.Common.ClosedDate` too (V-45).
- The error signature, `e1-` followed by 16 hexadecimal digits: scheme 1, the same in every build; a change that would move a signature of this scheme raises it.
- CSV: `Error signature`, `Known issues` and `Error trend` are appended after `Distinct errors`; the earlier columns keep their names and order.
- Cmdlet: `Get-AdoBuildTestError`, the 24th, with `-InputObject` and `-IncludeFlaky`, and its output type `AdoBuildTestError` with `AdoBuildTestErrorHistoryEntry` and the enums `AdoErrorKind`, `AdoErrorTrend`, `AdoErrorPresence` and `AdoKnownIssueStatus`.
- Behavior: `Get-AdoBuildFailure -IncludeWarnings` returns the failed records it left out when a record below them only succeeded with issues.
- Output types: `AdoTimelineRecord.TeamProject`.

## Bug fixes

| ID | Finding | Regression test | Files | Pre-fix failure |
| --- | --- | --- | --- | --- |
| R-1 | tooling-3: `Get-AdoTriagePageSummary` in `tests/Live/Triage.Live.ps1` read pages of one item up to its 50-page ceiling, so a list of more than 50 items never ended and V-14 stayed `INCONCLUSIVE`. The first page still holds one item, so that a list of two continues, and each token is then followed with pages of up to 1,000 items. | `tools/tests/LiveAudit.Tests.ps1: V-14 walks a list longer than the page ceiling to its end, after a first page of one item` | `tests/Live/Triage.Live.ps1`, `tools/tests/LiveAudit.Tests.ps1`, `docs/tooling.md` | Expected @($true, $true), but got @($true, $false).; Failed 1, passed 1, not run 134, total 136 |
| R-2 | tooling-4: the probes read the test runs of the build outside any check's own `try`, so a failed request reached the script's last `catch`, which failed every probe without a verdict, V-28 and V-36 included, though neither reads the runs. The runs are now read in a `try` of their own, and V-34, V-35, V-39 and V-44 fail with `CHECK_FAILED` when they could not be read. | `tools/tests/LiveAudit.Tests.ps1: fails only the probes that read the test runs when the runs cannot be read` | `tests/Live/Probes.Live.ps1`, `tools/tests/LiveAudit.Tests.ps1` | None needed: The defect is where the request sat in the script; the offline tests run single validation blocks and never a whole live script, so no test can run the old placement. |
| R-3 | core-tests-1: `FrenchTerminologyTests` looked for a bare colon only after a letter, a closing guillemet or a parenthesis, so `Build {0}: {1}` or `Étape 2: ouvrir` passed the French rule. A digit and a placeholder's closing brace now count too; a format such as `{0:N0}` and a time such as `9:15` are still left alone. No catalog string or help topic had the fault. | `FrenchTerminologyTests.TheColonRuleCatchesAnOrdinarySpaceAndNoSpace` | `tests/AdoToolkit.Core.Tests/Localization/FrenchTerminologyTests.cs` | Assert.Equal() Failure: Values differ, Expected: True, Actual: False, for "Build {0}: {1}" and "Étape 2: ouvrir"; Failed 2, passed 81, total 83 |
| R-4 | T-14 (`core-domain-2`): `LenientStringConverter` skipped a value that is not a string with `Utf8JsonReader.Skip`, which refuses any block of a streamed response that is not the last one, so such a page failed pass 1 or a history build. The converter now skips the value, which the serializer has already read whole, with `TrySkip`. | `ServerWireShapeTests.AnOddErrorMessageEarlyInALargePageReadsAsNone` | `src/AdoToolkit.Core/TestRuns/LenientStringConverter.cs`, `tests/AdoToolkit.Core.Tests/TestRuns/ServerWireShapeTests.cs` | Cannot skip tokens on partial JSON. Either get the whole payload and create a Utf8JsonReader instance where isFinalBlock is true or call TrySkip.; Failed 2, passed 21, total 23 |
| R-5 | T-18 (`core-reporting-4`): `ErrorClusters.ShortFrame` kept the text after the second-to-last dot, and the name of a constructor, `.ctor` or `.cctor`, starts with a dot of its own, so its type was lost. That dot now belongs to the name. | `ErrorClustersTests.AFrameShowsItsTypeAndMethod` | `src/AdoToolkit.Core/Reporting/TestFailures/ErrorClusters.cs`, `tests/AdoToolkit.Core.Tests/Reporting/TestFailures/ErrorClustersTests.cs` | Assert.Equal() Failure: Strings differ. Expected: "CheckoutPage..cctor()", Actual: ".cctor()"; Failed 2, passed 3, total 5 |
| R-6 | T-19 (`core-domain-3`): `AttemptGrouper.QualifierEnd` read a name as free text only when white space came before its last dot, so the dot inside `1.2` ended a class name. A part on either side of that dot that starts with a digit, as no namespace, type or method does, now makes the name free text too; a name of its own with spaces after its class, as JUnit writes `CartTests.adds an item`, keeps its class. | `AttemptClassificationTests.TitlesAndFreeTextNamesAreNotSplit` | `src/AdoToolkit.Core/TestRuns/AttemptGrouper.cs`, `tests/AdoToolkit.Core.Tests/TestRuns/AttemptClassificationTests.cs` | Assert.Equal() Failure: Strings differ. Expected: "1.2 Login works", Actual: "2 Login works"; Failed 1, passed 21, total 22 |
| R-7 | T-16 (`core-domain-1`, `help-1`): `BuildFailureDeriver.Derive` kept one set of the records with a qualifying record below them, failures and warnings alike, so a task that succeeded with issues hid its failed job. A failure now gives way only to a failure below it, and a warning to anything below it that qualifies. | `BuildFailureDeriverTests.DocumentedTimelinesHaveExpectedDeepestFailures` | `src/AdoToolkit.Core/Builds/BuildFailureDeriver.cs`, `tests/Fixtures/Timelines/mixed.json`, `tests/Fixtures/README.md`, `tests/AdoToolkit.Core.Tests/Builds/BuildFailureDeriverTests.cs`, `tests/AdoToolkit.PowerShell.Tests/Builds.Pester.ps1`, `docs/commands/en-US/Get-AdoBuildFailure.md`, `docs/commands/fr-CA/Get-AdoBuildFailure.md` | Assert.Equal() Failure: Strings differ. Expected: "Test › UI tests\|Test › UI tests › Run tests\|Test ›"···, Actual: "Test › UI tests › Run tests\|Test › API tests › Cal"···; Failed 1, passed 22, total 23 |
| R-8 | T-17 (`powershell-1`): `Save-AdoBuildLog` binds `-Project` from the `TeamProject` of a piped object, which a timeline record did not have, so the log of a build in another project than the connection's was asked of the connection's project. `TimelineService` now gives each record the project of its build. | `tests/AdoToolkit.PowerShell.Tests/Builds.Pester.ps1: saves the log of a piped timeline record from the project of its build` | `src/AdoToolkit.Core/Builds/AdoTimelineRecord.cs`, `src/AdoToolkit.Core/Builds/TimelineService.cs`, `tests/AdoToolkit.Core.Tests/Builds/BuildFailureDeriverTests.cs`, `tests/AdoToolkit.PowerShell.Tests/Builds.Pester.ps1`, `docs/commands/en-US/Get-AdoBuildTimeline.md`, `docs/commands/fr-CA/Get-AdoBuildTimeline.md`, `docs/commands/en-US/Save-AdoBuildLog.md`, `docs/commands/fr-CA/Save-AdoBuildLog.md` | Expected strings to be the same, but they were different. Expected: 'GET /Collection/%C3%89quipe%20Web/_apis/build/builds/401/logs?api-version=6.0 HTTP/1.1' But was: 'GET /Collection/Wrong/_apis/build/builds/401/logs?api-version=6.0 HTTP/1.1'; Failed 1, passed 12, total 13 |
| R-9 | T-15 (`core-infra-1`): `RetryPolicy.IsTransient` took a failed send for a lost connection only when its kind was a connection or name resolution error, or unknown with a socket error inside, so a connection that ended before the status line, `ResponseEnded` or an unknown error with the transport's `IOException` inside, failed the read at once. Both are now retried, on the operations that are safe to repeat. | `RetryPolicyTests.AConnectionLostBeforeTheStatusLineIsRetried` | `src/AdoToolkit.Core/Http/RetryPolicy.cs`, `tests/AdoToolkit.Core.Tests/Http/RetryPolicyTests.cs` | AdoToolkit.Core.Diagnostics.AdoRequestException : The server could not be reached, or the connection was lost. ---- System.Net.Http.HttpRequestException : An error occurred while sending the request.; Failed 2, passed 22, total 24 |
| R-10 | `core-infra-2`: `UpdateFolderCommit.MoveAsync` retried a sharing violation or an `UnauthorizedAccessException`, but `Directory.Move` reports a folder that holds a file open without sharing as an `IOException` with E_ACCESSDENIED, so one file held by a scanner failed the update. That error is now retried too, up to five attempts with growing delays. | `UpdateFolderCommitTests.AFileHeldOpenInTheNewFolderIsRetried` | `src/AdoToolkit.Core/Update/UpdateFolderCommit.cs`, `src/AdoToolkit.Core/Update/UpdateGuards.cs`, `tests/AdoToolkit.Core.Tests/Update/UpdateFolderCommitTests.cs` | AdoToolkit.Core.Diagnostics.AdoFileOutputException : Cannot write the file: <the new version folder> ---- System.IO.IOException : Access to the path '<the staged module folder>' is denied.; Failed 1, passed 23, total 24 |
| R-11 | `tooling-1`: `tools/guard-readonly.ps1` refused `--no-index` but not its implicit form: Git compares two files as `--no-index` does when a path lies outside the working tree, so `git diff /dev/null .env` printed a file that the deny rules protect. A rooted path, a home path that the shell expands (`~/.ssh`), a parent segment and a device name are now refused, and so is an empty word, which had made the guard fail and let the command through; the reason says how a path is written. | `tools/tests/Hooks.Tests.ps1: lets the read-only subagents run only git diff and the find command` | `tools/guard-readonly.ps1`, `tools/tests/Hooks.Tests.ps1`, `docs/tooling.md` | Expected $false, because 'git diff /dev/null .env' is not git diff or the find command alone, but got $true.; Failed 2, passed 15, total 17 |
| R-12 | `tooling-2`: `tools/guard-git.ps1` steps over the shell words `then` and `elif`, which the PowerShell parser reads as a command name, but not `else`, so a write in an `else` branch reached the guard as a command named `else`. The review's own `if` statement with that branch was blocked through the parser's error recovery; the same branch after another statement was not. `else` now stands with `then` and `elif`. | `tools/tests/Hooks.Tests.ps1: blocks Git commands that change state, run a program, or hide behind a prefix, a wrapper, or a shell` | `tools/guard-git.ps1`, `tools/tests/Hooks.Tests.ps1` | Expected $true, because 'echo clean; else git stash' reaches Git, but got $false.; Failed 2, passed 15, total 17 |
| R-13 | `tooling-5`: discovery treats every `.env*` name as sensitive (`SensitiveFileGlobs` in `tools/dev.ps1`), but the deny rules of `.claude/settings.json` and `.gitignore` named `.env` and `.env.*` only, so `.envrc` could be read, edited and committed. Both now name `.env*`, and a test ties the deny rules to the list of discovery. | `tools/tests/Hooks.Tests.ps1: denies reading and editing every name that discovery hides, and ignores every .env name` | `.claude/settings.json`, `.gitignore`, `tools/tests/Hooks.Tests.ps1` | Expected 'Read(/**/.env*)' to be found in collection @('Read(/**/.env)', 'Read(/**/.env.*)', …), because discovery hides .env*, but it was not found.; Failed 1, passed 17, total 18 |
| R-14 | `user-docs-3`: the signed-installation paragraph of `docs/guides/getting-started.md` left out the required choice between `-TimestampServer` and `-NoTimestamp` of the signing script, and did not name its two thumbprint parameters, so a command written from it failed. It now names them, the staged folder `artifacts\AdoToolkit\<version>` that both scripts take, and the certificate store, with an example whose version the release preparation bumps. | None | `docs/guides/getting-started.md`, `tools/package/Release.Common.ps1` | None needed: A guide's example runs in no test; the release tests run the bump of the declared version patterns, which the new one joins. |
| R-15 | `user-docs-1`, `user-docs-2`: three finished plans stayed in `docs/plans/`, so the archived 0.11.5 release notes linked to a plan path that did not exist, and ten code comments cited `D-8` or `D-1`, which the citation table of `docs/archive/README.md` does not map and which names another decision in each plan. The plans moved to `docs/archive/plans/` with their rows and links, and the comments say what they meant without the number. | None | `docs/archive/plans/0.11.5-release-speedup.md`, `docs/archive/plans/0.12.0-error-classifier.md`, `docs/archive/plans/0.12.5-playwright-errors-dense-by-error.md`, `docs/archive/plans/0.13.0-error-triage.md`, `docs/archive/plans/README.md`, `docs/archive/README.md`, `docs/release-0.12.0.md`, `docs/release-0.12.5.md`, `src/AdoToolkit.Core/Reporting/Errors/ErrorClassifier.cs`, `src/AdoToolkit.Core/Reporting/Errors/ErrorComparison.cs`, `src/AdoToolkit.Core/Reporting/Errors/ErrorOccurrence.cs`, `src/AdoToolkit.Core/TestRuns/ErrorMessageStart.cs`, `src/AdoToolkit.Core/TestRuns/HistoryBuildData.cs`, `src/AdoToolkit.Core/TestRuns/HistoryErrors.cs`, `src/AdoToolkit.Core/TestRuns/TestRunDtos.cs`, `tests/AdoToolkit.Core.Tests/Reporting/Errors/ErrorHistoryTests.cs`, `tests/AdoToolkit.Core.Tests/TestRuns/HistoryErrorsTests.cs` | None needed: A comment's citation changes no behavior, and no test reads whether it is mapped; the documentation stage of verify checks the moved links. |
| R-16 | A set built in a script without `Build.Definition.Id` reached the report as 0, and building the definition's link threw an `ArgumentOutOfRangeException` in English that ended the pipeline. The cmdlet checked `Build.Id` only, since the input guard leaves out integer members. It now checks the definition's ID too, as `Get-AdoBuildTestError` does. | `tests/AdoToolkit.PowerShell.Tests/BuildTestError.Pester.ps1: reports a set whose definition has no ID as incomplete input, and reads the next set` | `src/AdoToolkit.PowerShell/Commands/ExportAdoBuildTestFailureCommand.cs`, `tests/AdoToolkit.PowerShell.Tests/BuildTestError.Pester.ps1` | id ('0') must be a non-negative and non-zero value. (Parameter 'id'); Failed 1, passed 5, total 6 |
| R-17 | `Invoke-ScriptAnalyzerProcess` narrowed its process's module path to `$PSHOME\Modules` and relied on PowerShell to add back the user's and the shared module folders when the analyzer opened a runspace. PowerShell 7.7 adds nothing back, so the analyzer could not resolve a command of a build module installed for the user, such as PlatyPS's, and missed a call without its mandatory parameters. The three folders are now named. | `tools/tests/Lint.Tests.ps1: validates a call to a command of a build module` | `tools/lib/processes.ps1`, `docs/tooling.md` | Expected 'help.ps1:1 PSUseCmdletCorrectly' to be found in collection @('alias.ps1:2 PSAvoidUsingCmdletAliases', 'many.ps1:1 PSAvoidUsingCmdletAliases', ...), but it was not found.; Failed 3, passed 0, total 3; only Under PowerShell 7.7.0, with the build modules in the user's module folder |

### Existing tests changed

- ErrorFormsTests: the case that kept one class initialization error in two setups apart (A12 of the 0.12.0 plan) now joins them, and the two cases that read class initialization as a template read it as a wrapper.
- `ServerWireShapeTests.ResultListingsReadOnlyThePass1FieldsTheErrorMessageAndTheTrace`, formerly `ResultListingsReadOnlyThePass1FieldsAndTheErrorMessage`: the listing reads ten fields; `RunHistoryTests` reads the frames of the history fixtures.
- `TestBugResolutionTests.BugLinkedOnlyToTheTestCaseIsFoundThroughAnyWorkItemLinkType`: the field list of the bug read ends with the two new fields.
- `ByErrorViewTests` and `OverviewCardsTests`: every error has a row of facts and its heading ends with its trend and known issue, and the Error trend card joins the cards; the 16 failed-test goldens were regenerated through `update-goldens`.
- Report goldens in `tests/Fixtures/Reports/`, through `update-goldens`, each hunk reviewed. With the report, the 16 failed-test goldens changed for the stylesheet, the Error trend card, and the trend, the known issue and the row of facts of each error, and two were added, `testfailures-triage.en-US.html` and `testfailures-triage.fr-CA.html`: a window of builds with each trend and each known-issue state, and the Fixed errors; the skill now counts 18 failed-test goldens and 58 in all. After the review, `testfailures-large` and `testfailures-partial` changed in both cultures because a bug that could not be read no longer makes an error Tracked, and `testfailures-triage` in both for the note of Fixed errors.
- `CsvTestFailureRendererTests` and `TestFailureExport.Pester.ps1`: the header has three more names and a record three more cells.
- `Module.Pester.ps1`, `Help.Pester.ps1`, `tools/tests/Package.Tests.ps1` and `tools/tests/Portable.Tests.ps1`: 24 cmdlets.
- `BuildFailureDeriverTests.FiveDocumentedTimelinesHaveExpectedDeepestFailures` is now `DocumentedTimelinesHaveExpectedDeepestFailures`: a sixth timeline joins it.

### Findings not fixed

| Finding | Reason |
| --- | --- |
| `core-infra-3`: a hub URL is accepted as a collection URL | Low impact; refusing every path segment that starts with an underscore needs proof that no real collection path has one |
| `powershell-2`: the project of a typed input is not checked, at seven sites | Only an object made by hand reaches them, with no effect on triage; left for the next quality pass |
| `packaging-2`: a pipe in a release's summary line breaks a table row of the archive index | Release tooling; no summary line of this release holds one |
| In `Get-AdoBuildTestFailure … \| Get-AdoBuildTestError`, each configuration warning prints once per cmdlet | Each cmdlet reads the configuration itself, as `Export-AdoBuildTestFailure` does after `Get-AdoBuildTestFailure`; a review note of the last phase, left as it is |
| The current build's `TestCount` in `History` counts a flaky test that `-IncludeFlaky` would add | So that it agrees with Tests per build in the report, which counts it too; a review note of the last phase, left as it is |
| The tests of earlier builds are kept for every build without the failure limit, one entry per test and build | As the cells of history already are; a review note of the last phase, left as it is |
| The main session's `git diff --no-index /dev/null <file>` passes `tools/guard-git.ps1` | As before this release: the hooks are no sandbox, and the comment of the test that said otherwise is reworded; a review note of the last phase, left as it is |
| The findings of 0.12.5, 0.12.0, 0.11.5, 0.11.0, 0.10.5, 0.10.0, 0.9.15, 0.9.10, 0.9.5, 0.9.0, 0.8.5, 0.8.0, 0.7.10, 0.7.5, 0.7.0, 0.6.5 and 0.6.0 | Unchanged; see the [0.12.5](release-0.12.5.md#findings-not-fixed), [0.12.0](archive/release-0.12.0.md#findings-not-fixed), [0.11.5](archive/release-0.11.5.md#findings-not-fixed), [0.11.0](archive/release-0.11.0.md#findings-not-fixed), [0.10.5](archive/release-0.10.5.md#findings-not-fixed), [0.10.0](archive/release-0.10.0.md#findings-not-fixed), [0.9.15](archive/release-0.9.15.md#findings-not-fixed), [0.9.10](archive/release-0.9.10.md#findings-not-fixed), [0.9.5](archive/release-0.9.5.md#findings-not-fixed), [0.9.0](archive/release-0.9.0.md#findings-not-fixed), [0.8.5](archive/release-0.8.5.md#findings-not-fixed), [0.8.0](archive/release-0.8.0.md#findings-not-fixed), [0.7.10](archive/release-0.7.10.md#findings-not-fixed), [0.7.5](archive/release-0.7.5.md#findings-not-fixed), [0.7.0](archive/release-0.7.0.md#findings-not-fixed), [0.6.5](archive/release-0.6.5.md#findings-not-fixed) and [0.6.0](archive/release-0.6.0.md#findings-not-fixed) notes |

### Known limitations

| Limitation | Notes |
| --- | --- |
| V-44: traces in result listings | Whether Server 2020 lists failed results with `detailsToInclude=None` with their `stackTrace`, whose first frame of the test's own code is that of the result read alone. The trend of an error that only that frame identifies reads it; until V-44 passes, such an error's presence in an earlier build rests on its own tests. `tests/Live/Probes.Live.ps1` checks it |
| V-45: tags, closing date and any work item | Whether a work item batch with a field list returns `System.Tags` and `Microsoft.VSTS.Common.ClosedDate`, and reads by ID a work item of any type and project. Without the tags, a signature in a bug's title still names its error; without the date, a closed known issue shows its state alone, never **Closed before this build**. `tests/Live/Probes.Live.ps1` checks it |
| V-46: French network texts | The French forms, on the agents, of Winsock 10060, 10054 and 10053 and of the .NET Framework texts that the four new generic rules read are not confirmed; SqlClient's French texts were read from its package. Until they are, a timeout or a reset in the French stage lands under Generic errors only through a configured rule |
| The trend rests on V-39 | It reads the start of each error message that the result listing gives for an earlier build, which is V-39 of the [0.12.0 notes](archive/release-0.12.0.md#known-limitations), still open. A failed result listed without a message leaves its test's errors in that build unknown |
| `reporting.groupLanguages` rests on V-19 | It matches the names of stages, jobs, job instances and test runs that the failed-test retrieval reads, which the [verification ledger](archive/ado-toolkit-spec.md#25-verification-ledger) entry V-19 has still to confirm at work |
| .NET 10's connect timeout is no generic error | "A connection could not be established within the configured ConnectTimeout." matches no built-in rule; a configured rule covers it. Left for a later version |
| Messages that name a key or a value | .NET 10 writes the key or the value into the messages of `Arg_KeyNotFoundWithKey` and `Format_InvalidStringWithValue`, such as `The given key 'cart' was not present in the dictionary.`, so two keys give two errors. Left for a later version |
| The portable runtime's .NET | The portable asset bundles PowerShell 7.6.6, built on .NET 10.0.12, whose `System.Security.Cryptography.Pkcs` falls in the range of GHSA-846f-f764-76mx and GHSA-2fmv-rv2c-59x7, two denial-of-service flaws fixed in .NET 10.0.13; a PowerShell 7.6 release built on .NET 10.0.13 or later would bundle the fix. The installed module runs in the user's own PowerShell and is not affected by this bundle |
| Limits carried over | The [0.12.5](release-0.12.5.md#known-limitations), [0.12.0](archive/release-0.12.0.md#known-limitations), [0.11.5](archive/release-0.11.5.md#known-limitations), [0.11.0](archive/release-0.11.0.md#known-limitations), [0.10.5](archive/release-0.10.5.md#known-limitations), [0.10.0](archive/release-0.10.0.md#known-limitations), [0.9.15](archive/release-0.9.15.md#known-limitations), [0.9.10](archive/release-0.9.10.md#known-limitations), [0.9.5](archive/release-0.9.5.md#known-limitations), [0.9.0](archive/release-0.9.0.md#known-limitations), [0.8.5](archive/release-0.8.5.md#known-limitations), [0.8.0](archive/release-0.8.0.md#known-limitations), [0.7.10](archive/release-0.7.10.md#known-limitations), [0.7.5](archive/release-0.7.5.md#known-limitations) and [0.7.0](archive/release-0.7.0.md#known-limitations) known limitations still apply |

## Work-PC Live checks

0.13.0 adds V-44 to V-46, which only the work server and its agents can settle. The rules of the
[0.11.0 notes](archive/release-0.11.0.md#work-pc-live-checks) apply: counts and verdicts only, no
work value copied out.

| Rank | Check | Evidence to seek |
| --- | --- | --- |
| 1 | `tests/Live/Probes.Live.ps1` with `ADOTOOLKIT_LIVE_PROFILE`, `ADOTOOLKIT_LIVE_TEST_BUILD_ID` set to a build with a failed test, `ADOTOOLKIT_LIVE_OPEN_WORK_ITEM_ID` set to an open work item with a tag, and `ADOTOOLKIT_LIVE_CLOSED_WORK_ITEM_ID` set to a closed one, one of the two of another type than `Bug` or of another project | V-44: `PASS V-44 LISTED_FRAMES_AGREE`. `NO_TRACE_LISTED` or `LISTED_FRAMES_DIFFER` is a `FAIL`: the trend of an error that only its frame identifies then rests on its own tests. V-45: `PASS V-45 FIELDS_RETURNED`. `TAGS_ABSENT`, `CLOSED_DATE_ABSENT` or `WORK_ITEM_NOT_RETURNED` is a `FAIL`; `OTHER_TYPE_OR_PROJECT_REQUIRED` means both work items are bugs of the profile's project. The same run gives V-39 |
| 2 | `Export-AdoBuildTestFailure` on a build whose French stage met a network timeout or a connection reset, with `reporting.groupLanguages` set to the real stage names, then By error | V-46: those failures under **Generic errors** as **Network timeout** or **Connection reset**. A failure outside them is the text a configured rule must cover; note its kind, not its text |
| 3 | `tests/Live/TestFailures.Live.ps1` with `ADOTOOLKIT_LIVE_PROFILE` and `ADOTOOLKIT_LIVE_TEST_BUILD_ID`, and optionally `ADOTOOLKIT_LIVE_ASSIGNED_BUG_ID`, a bug known to have an assignee | V-37 now sends the nine fields of the bug read, `System.Tags` and `Microsoft.VSTS.Common.ClosedDate` among them: `PASS V-37 BUG_FIELDS_PRESENT_AND_SHAPED` shows that the two new fields do not stop the batch from returning `System.CreatedDate` and `System.AssignedTo` |
| 4 | The checks of the [0.12.5 notes](release-0.12.5.md#work-pc-live-checks) and the [0.12.0 notes](archive/release-0.12.0.md#work-pc-live-checks), with 0.13.0, on a build whose English and French stages failed, with `reporting.groupLanguages` set | V-39 to V-43, still open. With the languages declared, V-40's English and French attempts of one assertion share a group even when MSTest writes English in both stages |

## Validation

<!-- release-check:begin -->

| Check | Result |
| --- | --- |
| `verify`, every stage but `documentation`, with `ADOTOOLKIT_RELEASE_BUILD=1` | Passed: `powershell-lint`, `powershell-test`, `configuration`, `tooling-layout`, `workflow-lint` and `project-check`, with Microsoft.PowerShell.PlatyPS 1.0.3, Pester 5.9.1 and PSScriptAnalyzer 1.25.0 |
| Tests that passed | tooling Pester 451, Core tests (en-US) 2258, Core tests (fr-CA) 2094 and product Pester 241 |
| The `documentation` stage and the changelog and README tests | Passed on these notes, before the handoff |
| Version and package | MSBuild gives 0.13.0; `AdoToolkit/0.13.0` packaged from the verified build |
| Release assets | `AdoToolkit-0.13.0-win-x64.zip` 110,604,659 bytes, `AdoToolkit-0.13.0-win-x64.zip.sha256` 96 bytes, `AdoToolkit-0.13.0.zip` 996,244 bytes, `AdoToolkit-0.13.0.zip.sha256` 88 bytes and `Install-AdoToolkit.ps1` 13,567 bytes |
| Portable launcher | passed: AdoToolkit 0.13.0, PowerShell 7.6.6, Windows x64 |
| `Install-AdoToolkit.ps1 -WhatIf` | Accepted the checksum and the layout of `AdoToolkit-0.13.0.zip` |
| Content | Every file the gate checked is unchanged, apart from the changelog, these notes and the archive index |

CI builds its own assets: compare the published files with the `.sha256` files of the release.

<!-- release-check:end -->