---
document type: cmdlet
external help file: AdoToolkit.PowerShell.dll-Help.xml
HelpUri: ''
Locale: en-US
Module Name: AdoToolkit
ms.date: 11-30-2026
PlatyPS schema version: 2024-05-01
title: Get-AdoBuildTestError
---

# Get-AdoBuildTestError

## SYNOPSIS

Lists the errors of a pipeline run's failed tests, with their known issues and their trend.

## SYNTAX

### Default (Default)

```
Get-AdoBuildTestError [-InputObject] <AdoBuildTestFailureSet> [-IncludeFlaky]
```

## ALIASES

No aliases.

## DESCRIPTION

Emits one AdoBuildTestError per error of each AdoBuildTestFailureSet from Get-AdoBuildTestFailure, as the By error view of Export-AdoBuildTestFailure groups the failed attempts of its tests, in the same order: the specific errors, the error that is the primary error of the most tests first, then the generic errors. The errors of earlier builds of the history that the build is known to be without follow: each of their tests that ran in the build passed, or failed with other errors; a test that failed past testResults.maximumReportedFailures keeps an error of its out of the list. It sends no request and needs no connection: it reads the set, and the configuration file for reporting.errorRules, reporting.groupLanguages and reporting.knownIssues, which it applies as the report does; an entry of reporting.knownIssues of another collection than the set's names nothing. Each error carries its signatures, the text to put in a bug's title or tags or in reporting.knownIssues, the same in every build; whether a work item names it, by an entry of reporting.knownIssues or by one of its signatures in the title or the tags of a work item of the set, or only an open bug of the tests whose primary error it is tracks them; and its trend over the builds of the history of the set: New, StillFailing, Flaky when it came and went, Fixed, or Unknown when no earlier build says anything of it. Flaky tests, which failed and then passed in every stage, job or named test run, are left out of each error, and an error that only they had is not listed, as in the report, unless -IncludeFlaky is given.

## EXAMPLES

### Example 1

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError
```

Lists the errors of build 401 as a table of their trend, known issue status, known issues, test counts and the line of their message that names the error.

### Example 2

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError |
    Where-Object { $_.KnownIssueStatus -eq 'None' -and $_.Kind -eq 'Specific' -and $_.PrimaryTestCount -gt 0 } |
    Format-List Signatures, Trend, Tests, Message
```

Lists the specific errors of build 401's tests that no work item names and no open bug of the tests whose primary error it is tracks, with the signatures to put in a new bug. An error of earlier builds, which no test of build 401 has, has a PrimaryTestCount of 0 and is left out, as is an error that is no test's primary error.

### Example 3

```powershell
Get-AdoBuildTestFailure -BuildId 401 | Get-AdoBuildTestError | Where-Object Trend -EQ 'Fixed' |
    Select-Object Signature, LastSeenBuild, @{ Name = 'KnownIssues'; Expression = { $_.KnownIssues.Id } }
```

Lists the fixed errors, those of earlier builds that build 401 is without after one run of builds where they failed, with the last build where each was seen and the IDs of the work items that name it, to close.

## PARAMETERS

### -InputObject

Failure set from Get-AdoBuildTestFailure. Accepts pipeline input; each set produces its errors.

```yaml
Type: AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: 0
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -IncludeFlaky

Includes flaky tests, which failed and then passed in every stage, job or named test run. Without it they are left out of each error, and an error that only they had is not listed, as Export-AdoBuildTestFailure leaves them out of the report.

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

### CommonParameters

Supports common parameters including ErrorAction, ErrorVariable, Verbose, and Debug.

## INPUTS

### AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet

## OUTPUTS

### AdoToolkit.Core.Reporting.Errors.AdoBuildTestError

BuildId and BuildNumber, of the build whose failed tests were read; Signature, the first of Signatures in ordinal order, and Signatures, one per wording of the error, two when its English and French wordings were joined; Kind, Specific or Generic; Rule, the rule that named the error, a built-in rule by its ID, such as ConnectionRefused, and a rule of reporting.errorRules by its name, empty when no rule did; ExceptionType; Message, the whole message of the latest attempt of its first test that had it, or, for an error of earlier builds, the start of the message that the latest listing gave; TestCount, the tests that had it in a failed attempt, and PrimaryTestCount, those whose primary error it is, 0 for an error of earlier builds; Tests, the full names of its tests, those whose primary error it is first; KnownIssueStatus, Known, Tracked or None, and KnownIssues, the work items that name it for Known, the open bugs of the tests whose primary error it is for Tracked, the bug that tracks most of them first, each an AdoTestBug, of which a work item that the set did not read has its Id and WebUrl only; Trend; FirstSeenBuild and LastSeenBuild, the IDs of the builds of the history where it was seen first and last; History, one AdoBuildTestErrorHistoryEntry per build of the history, oldest first, the current build last, with BuildId, BuildNumber, IsCurrent, Presence, which is Present, Absent or Unknown, TestCount and WebUrl, empty when the history holds no earlier build; TeamProject and CollectionUri. An error is shown as a table of Trend, KnownIssueStatus, KnownIssues, PrimaryTestCount, TestCount and the line of Message that names the error, which after MSTest's `Test method … threw exception:` is the exception's line.

## NOTES

Requires PowerShell 7.6 on Windows. An earlier build is known by the start of the error messages that its result listing gave and by the frame of each test's own code that the listing's stack trace gave: whether Server 2020 lists them has not been confirmed at work (V-39, V-44). An error is present in an earlier build when one of those messages reads as it, one that the frame of the test's own code tells apart needing the same frame when both that build's listing and the set's build give one, and one of its own tests otherwise; it is absent when at least one of its tests ran there and none had it, each failed result of those tests having listed its message whole, not white space alone, and none of them rerun inside its task; otherwise that build says nothing of it and does not count. An error of earlier builds is listed only when each of its tests that fails in the set's build gave it in a message listed whole: a message that the listing cut reads as another text. A listing has no English and French pairing, so two wordings are one error across builds only when the set's build joined them. Whether Server 2020 returns the tags and the closing date of a work item, and reads one of any type and project, has not been confirmed at work (V-45).

## RELATED LINKS

[Get-AdoBuildTestFailure](Get-AdoBuildTestFailure.md)

[Export-AdoBuildTestFailure](Export-AdoBuildTestFailure.md)