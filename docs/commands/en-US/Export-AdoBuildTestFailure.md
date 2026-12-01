---
document type: cmdlet
external help file: AdoToolkit.PowerShell.dll-Help.xml
HelpUri: ''
Locale: en-US
Module Name: AdoToolkit
ms.date: 11-30-2026
PlatyPS schema version: 2024-05-01
title: Export-AdoBuildTestFailure
---

# Export-AdoBuildTestFailure

## SYNOPSIS

Writes one compact HTML failed-test report per failure set and downloads its JSON and text attachments: the small ones of every recent test run and the larger ones of the most recent run. With -Format Csv, writes one flat CSV file per set instead.

## SYNTAX

### Input (Default)

```
Export-AdoBuildTestFailure [-InputObject] <AdoBuildTestFailureSet> [-Format <TestFailureReportFormat>] [-Culture <string>] [-Path <string>] [-SkipAttachments] [-AllRunAttachments] [-AttachmentWindowDays <int>] [-IncludeFlaky] [-NoClobber] [-Open] [-Connection <AdoConnection>] [-WhatIf] [-Confirm]
```

## ALIASES

No aliases.

## DESCRIPTION

Renders each `AdoBuildTestFailureSet` from `Get-AdoBuildTestFailure` as one dark HTML report in
the report culture. The report has five views, in this order, plus a sixth for diagnostics when
there are any. Overview is a table with one row per failed test, each part in a column of its
own: its status and number, its Test Case number linked to the work item, its name and class,
its trend, its lowest-numbered open bug as a red chip with the number of the others, in a paler
red on screen with ✦ when that bug was opened after the build was queued, the status of each
group of attempts that ran it, and the first line of its latest error. In the trend, New says
that the build before this one ran the test and it passed, and Since and a date that the
test also failed or was flaky in the build before; the date is the day the first build of that
run of failures finished, the chip links to that build's test results, and its title says how
many builds in a row. Nothing is said when the build before this one could not be read, did
not run the test or ended it with another outcome. Under the table, cards sum up the build:
new and recurring tests, the most common errors, the tests with a generic error, the tests
without an open bug, the errors by trend when the history holds an earlier build and an error
has a trend, a known issue or a bug that tracks its tests and, when attempts are grouped, each
group. Runs
and history shows the run history as a chart and as a table of builds, then lists the build's
test runs with their ID, the attempt numbers that they have, of the stage, the job or the job
instance, their duration, test counts, reported tests and listed and downloaded attachments,
and marks the latest run; a table of the reported tests ends it, with their outcome in each
build and their trend. Details has one card per test with its run history, one chip per build
with the day it finished, told apart by glyph and shape as well as colour, and the same trend;
its open bugs, each as a chip linked to the work item with its title and state, then, for a bug
that was read whole, the day it was filed, New when it was filed after the build was queued,
and who it is assigned to or Unassigned; and its attachments, each file name once, from the
last attempt that has it. An attempt's Failing since names that build by its number when it is
in the history. By error groups the same rows by error: each error of a failed attempt is a
group, ignoring URLs, GUIDs, paths, hexadecimal IDs, times followed by AM or PM, numbers, case, accents, the spacing before the colon after an exception's type, and the values that a recognized framework message reports, such as an actual value, and the English and French
wordings of one error are one group when one test failed with both at the same place. The page
URL that a Playwright assertion expects counts by its path, though, without host, query or
fragment, and ignoring a segment that is only a number or an ID. A setup or cleanup failure of
MSTest or NUnit, and an exception whose text only says that it holds others, such as
AggregateException, count as the error they hold, with their own text after that error's line.
An error that nothing identifies, such as an MSTest, NUnit or xUnit assertion that expects only
a number or True with no message of the test's own, or an exception with one of the runtime's
own English messages, is told apart by the method of the test's own code where it failed, or,
with MSTest 4 and NUnit 4, which write the call, by the assertion as the test wrote it; a
Playwright assertion is told apart by its element. A test is
listed under its primary error, its most frequent one with generic errors aside, and greyed under
its other errors; its Errors column says on one line how many failed attempts had the error and
links the others. Generic errors, which a built-in rule or a generic rule of reporting.errorRules names, follow the others
under a heading of their own. Each group names its exception type or its rule and shows on one
line, cut at the width of the table and whole when the pointer rests on it, the line of its
first test, with the Expected and Actual lines of a recognized xUnit or NUnit message and, for a
recognized Playwright message, the element it waited for, read from its call log, marking the
parts that differ between its tests, then, when the history holds an earlier build, the error's
trend over the builds of the history: New, Still failing, Flaky across builds, Fixed or Trend
unknown; and whether a work item names it: Known issue #n when an entry of
reporting.knownIssues for the set's collection names it, by signature or pattern, or a work
item of the set holds one of its signatures in its title or tags, Tracked by #n (k of m tests)
when only an open bug of the tests whose primary error it is tracks them, and No known issue
otherwise. A group of two tests or more, or of an error with several wordings, says what its
tests share, with the most common value of each part that differs, and shows a sample message;
every error says, when the history holds an earlier build, the earlier build where it was first
seen and its tests in each build of the history, then the work items that name it, with Closed
before this build when one was closed before the build was queued, and its signature, such as
e1-3c5e5a75c58d5dfe, the same in every build, to put in a bug's title or tags or in
reporting.knownIssues. The Fixed errors follow every error of the build, and show in a build
without a failed test too: the errors of earlier builds that this build is known to be without,
with the tests that had them. The Overview's Error trend card counts the errors by trend and,
when the report shows errors of the build, those marked No known issue. Open bugs
opens on a line counting the bugs it lists and how many of them were opened after the build was queued, the second count left out
when the build has no queue time, then lists each bug once, on one line with the day it was
filed, who has it and what it covers, then the tests linked to it, and says whether each link
comes from a test result, the Test Case or both, and how many failed results a link through
test results reaches when it is not all of them; tests of the same Test Case without the bug
follow, and the tests without an open bug come last. The bug with the most tests comes first,
and a bug that could not be read comes last, as a grey chip marked Not read. A bug is open
unless its state is in the Completed or Removed state category; a closed bug is not shown, and
a bug that could not be read does not count as open. The day a bug was filed, the New marker
and the assignee are shown only for a bug that was read whole; a bug that could not be read
says only Not read. New means filed at or after the build's queue time, which is the only
threshold the data supports: there is no upper bound, so a report regenerated for an older
build can mark a bug that was filed for a later one, and the day beside the marker settles it.
When and where the report was made is shown under every view. Every group, attempt and
attachment preview starts collapsed, and every attempt holds its own full error message and
stack trace, even when an earlier attempt of the same test had the same text. Every date and
time is shown in the time zone of the computer that runs the export, like the report's
generation time.

When the build's test runs carry different stage, job or run names, for example one stage
per language, each card groups its attempts by them and the overview shows one status column
per group. The label uses the shortest name that tells the groups apart: the stage name,
then the job name, then the job instance, then the run name. A run named like another run of
the same job plus ` (attempt N)`, where N is its job attempt, is a retry of that run and
stays in its group. Runs without distinct names keep one list.

Flaky tests are left out unless `-IncludeFlaky` is supplied; the header still counts
them. The report is complete with scripts blocked. A small static script, allowed by a
hash-based Content Security Policy, adds view switching, search, keyboard navigation and
copy, and makes the counts at the top of the report shortcuts to their filters. It opens the
attempt of a test's latest error when the test is reached from its row or with j or k,
opens a stack trace that has a frame of the test's own code with the framework frames
hidden, and opens error messages wrapped; copying and printing keep every frame. Search
matches every word you type, ignoring case and accents, against the whole card, including collapsed
attempts: error messages, stack traces, inline JSON and text attachments, stage and job
names, run and attempt fields, the days of the run history, and bug titles, states, filing days
and assignees. A
Test Case ID matches with or
without `#`. When at least one test has an open bug, the Without an open bug filter shows
only the tests that no open bug tracks yet.

Attachments appear only for test runs that started within `-AttachmentWindowDays` days
of the export, 7 by default; a run without a start date counts as outside. Older runs keep
every attempt, but their attachments are left out. Every attachment name links to the
attachment in Azure DevOps, which the browser downloads with your Windows sign-in. Only JSON
(`.json`) and text (`.txt`, `.log`) attachments are ever downloaded by the export; PNG,
HTML and other attachments stay links, whatever the switches. By default, JSON and text
files of at most `maximumInlineJsonBytes` (256 KiB) are downloaded from every run inside the
window, and larger ones only from the most recent test run. The latest run is the last in
attempt order: stage, phase and job attempt, then start date and run ID. A larger file of an
older run stays a link: the export does not fall back to an older run for those. A file of an
older run that declares no size is downloaded and kept only if it is at most
`maximumInlineJsonBytes`. When no run has a file to download, no attachment folder is
created and no connection is needed. A set gathered with
`Get-AdoBuildTestFailure -SkipAttachments` lists no attachment, so its export downloads
nothing and needs no connection, whatever the switches; its report says that the attachments
were not listed, in the header and in Runs and history, instead of counting them.

Use `-AllRunAttachments` to download the larger JSON and text files from every run inside
the window too, or `-SkipAttachments` to download none. `-SkipAttachments` takes precedence
if both are supplied. Selected attachments are downloaded into a folder named
`<report base name>.files-<UTC stamp>` beside the report, the latest run first and then the
older runs, each in report order, so the total size limit is never used up by older runs
first. Up to `testResults.maximumConcurrentRequests` files, 6 by default, are read at the
same time; each file's outcome is still decided in that order, so the limits, the warnings
and the files are the same as when one file is read at a time. Local files use toolkit names:
`r<run>-<result>[-s<sub-result>]-a<attachment>.<ext>`, where `.log` files are saved as
`.txt`. Remote names are display text and never become paths.

Downloaded content is checked before it is previewed: JSON must parse, and text must be
UTF-8 or UTF-16 with a byte order mark. A failed check saves the file as `.bin` and links it
without a preview. A preview is shown, and searchable, only for files up to
`maximumInlineJsonBytes` and while the report's inline total stays within
`maximumInlineTotalBytes`; larger files are linked only. The previews of the latest run are
chosen first, then those of older runs. Size limits (`maximumAttachmentBytes`,
`maximumTotalAttachmentBytes`) and failed downloads produce warnings; affected attachments
retain their Azure DevOps name, size and download link.
Authentication, authorization and cancellation stop the export.

The report and its folder are committed in this order: download into a temporary
folder, render and validate a temporary report, rename the folder, then replace the
report. A failure before replacement leaves the previous report and folder unchanged.
Old generation folders of the same report are removed after replacement; cleanup
failures produce warnings and the new report stays committed. Reparse points are
skipped and never followed.

With `-Format Csv`, the export writes one flat CSV file per set instead, for a spreadsheet
or a script. It links no attachment, so it downloads nothing and needs no connection;
`-SkipAttachments`, `-AllRunAttachments`, `-AttachmentWindowDays` and `-Culture` have no
effect on it. The file holds one header row, then one row per test of the report, in report
order, flaky tests included only with `-IncludeFlaky`. The columns, in this order, are
Build, Ordinal, Test, Title, Classification, Attempts, Latest error, Owner, Priority,
Test case ID, Test case state, Open bugs, Bug IDs, Bug states, New, Since, Primary error,
Error kind, Error rule, Distinct errors, Error signature, Known issues and Error trend. Build is the
build ID and Ordinal the test's number in the report. Test is the full test name.
Classification is Failed or Flaky. Attempts counts the test's attempts. Latest error is the
whole message of the error that the report's table shows the first line of, with its line
breaks. Owner is the display name, followed by the unique name in angle brackets. Test case
state is filled when the Test Case was read. Open bugs counts the test's open bugs. Bug IDs
and Bug states list every bug of the test's bug list, in ID order, separated by a semicolon
and a space; a bug that could not be read has an empty state. New is True when the build
before this one ran the test and it passed, False when the test also failed or was flaky in
the build before, and empty otherwise: when that build could not be read, did not run the
test or ended it with another outcome. Since is the day, as yyyy-MM-dd, that the first build
of that run of failures finished, in the time zone of the computer that runs the export, or
that build's number when the day is not known; it is empty unless New is False. Primary
error is the whole message of the test's primary error, the one that By error lists the test
under, from the latest attempt that had it. Error kind is Specific, or Generic for an error
that a generic rule names. Error rule names the rule that named that error: a rule of
reporting.errorRules by its name, a built-in rule by its ID, such as ConnectionRefused.
Distinct errors counts the errors of the test's failed attempts. Error signature lists every
signature of the primary error, one per wording, and Known issues the IDs of the work items
that name it, each separated by a semicolon and a space; a bug that only tracks the test is in
Bug IDs, not in Known issues. Error trend is the primary error's trend over the builds of the
history: New, StillFailing, Flaky or Unknown. For a test without an error message, Primary
error, Error kind, Error rule, Error signature, Known issues and Error trend are empty and
Distinct errors is 0.

The header names are English in every culture. Numbers and True or False use the invariant
culture, and dates are yyyy-MM-dd; Azure DevOps text is written as the server sent it. The
file is UTF-8 with a byte order mark, with a comma between fields, CRLF after every row and
RFC 4180 quoting: a field that holds a comma, a quote or a line break is enclosed in
quotes, and its quotes are doubled. A text field that starts with =, +, -, @, a tab or a
carriage return gets an apostrophe in front of it, so that a spreadsheet shows it as text
instead of reading it as a formula; numbers and dates never do. The file is written to a
temporary file beside the target, checked, then moved into place.

## EXAMPLES

### Example 1

```powershell
Get-AdoBuild -Definition 'Main Build' -Branch main -Latest -Result Failed |
    Get-AdoBuildTestFailure -HistoryCount 15 |
    Export-AdoBuildTestFailure -Culture fr-CA -Path .\triage -Open
```

Writes `.\triage\Build-<id>-TestFailures.html` in French with its attachment folder,
then opens the report. The `triage` directory is created when it does not exist.

### Example 2

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Export-AdoBuildTestFailure -Path .\build-401.html -SkipAttachments -WhatIf
```

Retrieves the failure set, then names the report that would be written. The export
makes no attachment-content requests and writes no files; the upstream
`Get-AdoBuildTestFailure` still retrieves data from Azure DevOps.

### Example 3

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Export-AdoBuildTestFailure -IncludeFlaky -AllRunAttachments -AttachmentWindowDays 14
```

Includes flaky tests and downloads JSON and text attachments from every test run that
started in the last 14 days.

### Example 4

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Export-AdoBuildTestFailure -Format Csv -Path .\triage
Import-Csv -LiteralPath .\triage\Build-401-TestFailures.csv | Where-Object 'Open bugs' -eq 0 | Select-Object Test, 'Latest error'
```

Writes `.\triage\Build-401-TestFailures.csv` into the existing `triage` directory without
downloading any attachment, then lists the tests that no open bug tracks yet, with their
latest error.

## PARAMETERS

### -InputObject

Failure set from Get-AdoBuildTestFailure. Accepts pipeline input; each set produces one report.

```yaml
Type: AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Input
  Position: 0
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Format

Html (default) writes the report and downloads attachments; Csv writes one flat CSV file per set instead, with one row per test of the report, and downloads nothing.

```yaml
Type: AdoToolkit.Core.Reporting.TestFailures.TestFailureReportFormat
DefaultValue: 'Html'
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Culture

Report culture, for example en-US or fr-CA. Defaults to the configured report culture, then the session culture. An unsupported culture falls back to English with a warning. Has no effect with -Format Csv, whose header and values are the same in every culture.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Path

FileSystem directory, or an .html file when exactly one set arrives; each later set then gets a per-input error. A directory that does not exist yet is created when the report is written, never with -WhatIf; a path with another file extension is rejected, and a trailing separator always means a directory. The default name is Build-<id>-TestFailures.html and the default directory is the Downloads known folder. With -Format Csv, an existing directory, which receives Build-<id>-TestFailures.csv, or a .csv file in an existing directory when exactly one set arrives. Any other path, a directory that does not exist included, is rejected before anything is written: with an InvalidArgument error when it does not end in .csv, and otherwise with an AdoFileOutput error. Wildcards are not expanded.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -SkipAttachments

Downloads nothing and creates no folder; attachments of runs inside the window are listed with their Azure DevOps names, sizes and download links. Takes precedence over -AllRunAttachments. Has no effect with -Format Csv, which downloads nothing.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -AllRunAttachments

Downloads JSON and text attachments of any size from every run inside the attachment window. Without it, runs other than the most recent give only their files of at most maximumInlineJsonBytes. PNG and HTML attachments are never downloaded. Existing per-file and total size limits still apply. Has no effect with -SkipAttachments or -Format Csv.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -AttachmentWindowDays

Days before the export, from 1 to 365, in which a test run must have started for its attachments to appear and be downloaded. Older runs keep every attempt but lose their attachments; a run without a start date counts as outside. Defaults to 7. Has no effect with -Format Csv.

```yaml
Type: System.Int32
DefaultValue: '7'
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -IncludeFlaky

Includes flaky tests, which failed and then passed in every stage, job or named test run. Without it they are left out of the report and only counted in its header, and a CSV file has no row for them; a test left out can still be the one that joined two wordings of an error in By error.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -NoClobber

Refuses an existing report or CSV file before any download and never replaces one created meanwhile.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Open

Opens each committed report or CSV file with the default handler. A file that cannot be opened produces a warning and is still returned.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Connection

Explicit connection used for attachment downloads; overrides the active runspace connection. When attachments are downloaded, a set from another collection produces a per-input error. Not used with -Format Csv.

```yaml
Type: AdoToolkit.Core.Connections.AdoConnection
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -WhatIf

Names the report and the attachment folder, or the CSV file, without requests, downloads or writes.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases:
- wi
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Confirm

Asks once per report or CSV file before downloading attachments and writing.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases:
- cf
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### CommonParameters

Supports ErrorAction, ErrorVariable, WarningVariable, Verbose, and Debug.

## INPUTS

### AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet

## OUTPUTS

### System.IO.FileInfo

The committed report or CSV file. When attachments were downloaded, its AttachmentDirectory note property holds the folder path. No object with WhatIf. The file's file:/// address is also written to the information stream with the PSHOST tag, so it shows in the console like Write-Host output; -InformationAction Ignore hides it. Nothing is written with WhatIf or when the export fails.

## NOTES

Requires PowerShell 7.6 on Windows and Azure DevOps Server 2020. Downloaded attachments are work data and stay on this machine. How Server 2020 answers several downloads at once has not been confirmed at work (V-33). With -Verbose, each step of the export writes one line with its milliseconds: the attachment downloads, with the files written and the requests sent; the rendered report, with its size in bytes; the check of the report; and its move into place, which also removes earlier attachment folders. When nothing is downloaded, the downloads line keeps its place with 0 files and 0 requests. A last line gives the build, the downloaded attachments, the requests and the elapsed time. Attachment routes, version and fields await server confirmation (V-23), as do the stage, job and run names used for grouping and the run name retry suffix (V-19), and browser behavior from local files awaits confirmation under the work browser policy (V-27). Whether Server 2020 returns the bug's creation date and assignee in a work item batch field projection has not been observed at work (V-37); without them a bug's line shows no day, no ✦ marker and no assignee, with no warning. In By error, a test's row also says whether the error messages that its previous failed build listed include a wording of its primary error, from the ErrorMessages of its history; nothing is said when the comparison could be wrong, and whether Server 2020 lists the messages has not been confirmed at work (V-39). The trend of an error rests on those messages and on the frame of the test's own code that the listing's stack trace gives, which has not been confirmed at work either (V-44); a build that says nothing of an error, because it could not be read, none of its tests ran there, a message of theirs was not listed whole, a failed result of theirs listed no message or white space only, or one of them was rerun inside its task, does not count. Whether Server 2020 returns the tags and the closing date of a work item, and reads one of any type and project, has not been confirmed at work (V-45): without the tags, a signature in a title still names a known issue, and without the closing date a closed known issue shows its state alone. The French texts of Windows and .NET Framework that the built-in generic rules would need, and those of the runtime's own messages, which the report reads as any other text (V-41, V-46), and the texts of chromedriver (V-42) are not confirmed at work, and neither are the MSTest texts that the agents produce in each language, on which the joining of English and French wordings depends when reporting.groupLanguages does not name the groups of each language (V-40), nor whether the Playwright version on the agents writes the forms that the report recognizes and keeps the call log in its error message (V-43).

## RELATED LINKS

[Get-AdoBuildTestFailure](Get-AdoBuildTestFailure.md)

[Get-AdoBuildTestError](Get-AdoBuildTestError.md)

[Get-AdoBuild](Get-AdoBuild.md)
