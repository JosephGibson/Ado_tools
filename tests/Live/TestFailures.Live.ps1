[CmdletBinding()]
param()
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$WarningPreference = 'SilentlyContinue'
$VerbosePreference = 'SilentlyContinue'
$DebugPreference = 'SilentlyContinue'
$InformationPreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'Live.Common.ps1')

# Opt-in, installed module only (signed or unsigned). Holds every response and downloaded byte in memory and
# writes nothing. Never prints work values: only PASS|FAIL|INCONCLUSIVE <V-ID> <structural note>.
$checkStates = [System.Collections.Generic.List[string]]::new()
$items = @('V-19', 'V-20', 'V-21', 'V-22', 'V-23', 'V-24', 'V-25', 'V-30', 'V-37')
function Write-AdoLiveResult {
    param([Parameter(Mandatory = $true)][string] $Text)
    $checkStates.Add($Text.Split(' ')[0])
    Write-Output $Text
}

$buildId = 0
$rerunId = 0
$reattemptId = 0
if ([string]::IsNullOrWhiteSpace($env:ADOTOOLKIT_LIVE_PROFILE) -or
    -not [int]::TryParse($env:ADOTOOLKIT_LIVE_TEST_BUILD_ID, [ref] $buildId) -or $buildId -lt 1) {
    foreach ($item in $items) { Write-AdoLiveResult "INCONCLUSIVE $item PROFILE_AND_TEST_BUILD_REQUIRED" }
    exit 2
}
$hasRerun = [int]::TryParse($env:ADOTOOLKIT_LIVE_RERUN_BUILD_ID, [ref] $rerunId) -and $rerunId -gt 0
$hasReattempt = [int]::TryParse($env:ADOTOOLKIT_LIVE_REATTEMPT_BUILD_ID, [ref] $reattemptId) -and $reattemptId -gt 0
# A bug the developer knows is assigned. Without it, an absent System.AssignedTo cannot be told
# from nobody assigned, and V-37 settles only the creation date.
$assignedBugId = 0
$hasAssignedBug = [int]::TryParse($env:ADOTOOLKIT_LIVE_ASSIGNED_BUG_ID, [ref] $assignedBugId) -and $assignedBugId -gt 0
# The bugs the module reported, handed from the V-30 block to V-37.
$reportedBugs = @()

function Invoke-AdoTestRequest {
    param([Parameter(Mandatory = $true)][string] $Uri, [string] $Accept = 'application/json')
    $response = Invoke-WebRequest -Uri $Uri -Method Get -UseDefaultCredentials -SkipHttpErrorCheck -MaximumRedirection 0 `
        -Headers @{ 'Accept-Language' = $PSUICulture; Accept = $Accept } -TimeoutSec $connection.RequestTimeoutSeconds
    if ([int] $response.StatusCode -ne 200) { throw 'HTTP_STATUS_DIFFERS' }
    return $response
}

# The work item batch read, as the module sends it for a Test Case and its links.
function Invoke-AdoTestBatch {
    param([Parameter(Mandatory = $true)][string] $Body)
    $response = Invoke-WebRequest -Uri ($connection.CollectionUri.AbsoluteUri.TrimEnd('/') + '/_apis/wit/workitemsbatch?api-version=6.0') `
        -Method Post -Body $Body -ContentType 'application/json' -UseDefaultCredentials -SkipHttpErrorCheck -MaximumRedirection 0 `
        -Headers @{ 'Accept-Language' = $PSUICulture; Accept = 'application/json' } -TimeoutSec $connection.RequestTimeoutSeconds
    if ([int] $response.StatusCode -ne 200) { throw 'HTTP_STATUS_DIFFERS' }
    return $response
}

function Test-AdoLiveProperty {
    param([Parameter(Mandatory = $true)][AllowNull()][object] $Object, [Parameter(Mandatory = $true)][string] $Name)
    return $null -ne $Object -and $null -ne $Object.PSObject.Properties[$Name]
}

function Get-AdoLiveMissingField {
    param([Parameter(Mandatory = $true)][object] $Object, [Parameter(Mandatory = $true)][string[]] $Names)
    return ,@($Names | Where-Object { -not (Test-AdoLiveProperty -Object $Object -Name $_) })
}

# TopSkip enumeration with the toolkit's own rule: advance by the count returned, stop when empty.
function Get-AdoLiveTopSkip {
    param(
        [Parameter(Mandatory = $true)][string] $BaseUri,
        [Parameter(Mandatory = $true)][string] $Query,
        [Parameter(Mandatory = $true)][int] $Top
    )
    $items = [System.Collections.Generic.List[object]]::new()
    $skip = 0
    for ($page = 0; $page -lt 50; $page++) {
        $uri = $BaseUri + '?' + $Query + '&%24top=' + $Top.ToString([cultureinfo]::InvariantCulture) +
            '&%24skip=' + $skip.ToString([cultureinfo]::InvariantCulture)
        $data = (Invoke-AdoTestRequest -Uri $uri).Content | ConvertFrom-Json
        if (-not (Test-AdoLiveProperty -Object $data -Name 'value')) { throw 'INVALID_PAGE' }
        $batch = @($data.value)
        foreach ($item in $batch) { $items.Add($item) }
        if ($batch.Count -eq 0) { return [pscustomobject]@{ Items = $items.ToArray(); Complete = $true } }
        $skip += $batch.Count
    }
    return [pscustomobject]@{ Items = $items.ToArray(); Complete = $false }
}

function Get-AdoLiveBuildRunList {
    param([Parameter(Mandatory = $true)][string] $ProjectBase, [Parameter(Mandatory = $true)][int] $BuildId)
    $buildUri = [uri]::EscapeDataString('vstfs:///Build/Build/' + $BuildId.ToString([cultureinfo]::InvariantCulture))
    return Get-AdoLiveTopSkip -BaseUri ($ProjectBase + '/_apis/test/runs') `
        -Query ('api-version=6.0&buildUri=' + $buildUri + '&includeRunDetails=true') -Top 100
}

try {
    . (Join-Path $PSScriptRoot '../../tools/package/Package.Common.ps1')
    # The newest installed release; a signed release must verify throughout, an unsigned one is accepted.
    $null = Import-AdoInstalledModule
    $connection = Connect-Ado -Profile $env:ADOTOOLKIT_LIVE_PROFILE
    if ([string]::IsNullOrWhiteSpace($connection.DefaultProject)) {
        foreach ($item in $items) { Write-AdoLiveResult "INCONCLUSIVE $item PROFILE_DEFAULT_PROJECT_REQUIRED" }
        exit 2
    }
    $projectBase = $connection.CollectionUri.AbsoluteUri.TrimEnd('/') + '/' + [uri]::EscapeDataString($connection.DefaultProject)
    $buildText = $buildId.ToString([cultureinfo]::InvariantCulture)

    # V-25: BuildGet fields and the BuildsList history parameters.
    $build = $null
    try {
        $build = (Invoke-AdoTestRequest -Uri ($projectBase + '/_apis/build/builds/' + $buildText + '?api-version=6.0')).Content | ConvertFrom-Json
        $missing = Get-AdoLiveMissingField -Object $build -Names @('id', 'definition', 'buildNumber')
        # The history window is built from the definition, so a missing field is reported first.
        if ($missing.Count -gt 0) { Write-AdoLiveResult "FAIL V-25 BUILD_FIELDS_MISSING $($missing -join ',')" }
        else {
            $composed = 'vstfs:///Build/Build/' + $buildText
            $uriAgrees = (Test-AdoLiveProperty -Object $build -Name 'uri') -and ([string] $build.uri) -eq $composed
            $bound = Get-AdoLivePropertyValue $build 'finishTime'
            if ($null -eq $bound) { $bound = Get-AdoLivePropertyValue $build 'queueTime' }
            $window = $projectBase + '/_apis/build/builds?api-version=6.0&definitions=' +
                ([int] $build.definition.id).ToString([cultureinfo]::InvariantCulture) +
                '&statusFilter=completed&queryOrder=finishTimeDescending'
            if ($null -ne $bound) {
                $maxTime = ([datetimeoffset] $bound).ToUniversalTime().ToString('o', [cultureinfo]::InvariantCulture)
                $window += '&maxTime=' + [uri]::EscapeDataString($maxTime)
            }
            $branch = [string] (Get-AdoLivePropertyValue $build 'sourceBranch')
            if (-not [string]::IsNullOrEmpty($branch)) { $window += '&branchName=' + [uri]::EscapeDataString($branch) }
            $history = @(((Invoke-AdoTestRequest -Uri $window).Content | ConvertFrom-Json).value)
            $ordered = $true
            $previous = $null
            foreach ($entry in $history) {
                if (-not (Test-AdoLiveProperty -Object $entry -Name 'finishTime') -or $null -eq $entry.finishTime) { continue }
                $current = [datetimeoffset] $entry.finishTime
                if ($null -ne $previous -and $current -gt $previous) { $ordered = $false }
                $previous = $current
            }
            if ($history.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-25 BUILD_FIELDS_PRESENT_HISTORY_WINDOW_EMPTY' }
            elseif (-not $ordered) { Write-AdoLiveResult 'FAIL V-25 HISTORY_ORDER_DIFFERS' }
            elseif (-not $uriAgrees) { Write-AdoLiveResult 'PASS V-25 FIELDS_AND_WINDOW_AGREE_URI_FORM_DIFFERS' }
            else { Write-AdoLiveResult 'PASS V-25 FIELDS_WINDOW_AND_URI_FORM_AGREE' }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-25 CHECK_FAILED' }

    # V-19: TestRunsList route, version, buildUri filter, includeRunDetails and TopSkip paging.
    $runs = @()
    $hasAttempt = $false
    try {
        $listing = Get-AdoLiveBuildRunList -ProjectBase $projectBase -BuildId $buildId
        $runs = @($listing.Items)
        $missing = @()
        foreach ($run in $runs) {
            $missing += Get-AdoLiveMissingField -Object $run -Names @('id')
            if (@(Get-AdoLiveAttemptTuple $run | Where-Object { $_ -gt 0 }).Count -gt 0) { $hasAttempt = $true }
        }
        $missing = @($missing | Sort-Object -Unique)
        if ($runs.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-19 NO_RUNS_FOR_BUILD' }
        elseif ($missing.Count -gt 0) { Write-AdoLiveResult "FAIL V-19 RUN_FIELDS_MISSING $($missing -join ',')" }
        elseif (-not $listing.Complete) { Write-AdoLiveResult 'INCONCLUSIVE V-19 PAGE_LIMIT_REACHED_FIELDS_AGREE' }
        elseif ($hasAttempt) { Write-AdoLiveResult 'PASS V-19 ROUTE_FIELDS_PAGING_AND_PIPELINE_ATTEMPT_AGREE' }
        else { Write-AdoLiveResult 'PASS V-19 ROUTE_FIELDS_AND_PAGING_AGREE_NO_PIPELINE_ATTEMPT' }
        # Report grouping names are counted per level, never printed: distinct names other than __default.
        $counts = foreach ($level in @(@('stageReference', 'stageName'), @('phaseReference', 'phaseName'), @('jobReference', 'jobName'))) {
            @($runs | ForEach-Object {
                [string] (Get-AdoLivePropertyValue (Get-AdoLivePropertyValue (Get-AdoLivePropertyValue $_ 'pipelineReference') $level[0]) $level[1])
            } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and $_ -ne '__default' } | Sort-Object -Unique).Count
        }
        if ($runs.Count -gt 0) {
            Write-AdoLiveResult ('NOTE V-19 PIPELINE_NAMES STAGES=' + $counts[0].ToString([cultureinfo]::InvariantCulture) +
                ' PHASES=' + $counts[1].ToString([cultureinfo]::InvariantCulture) + ' JOBS=' + $counts[2].ToString([cultureinfo]::InvariantCulture))
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-19 CHECK_FAILED' }

    # V-20: TestResultsList $top maximum, $skip paging, listed fields, outcome spellings, and
    # whether the server outcomes filter hides rerun groups (filtered versus unfiltered counts).
    $results = @()
    try {
        if ($runs.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-20 NO_RUNS_FOR_BUILD' }
        else {
            $runBase = $projectBase + '/_apis/test/Runs/' + ([int] $runs[0].id).ToString([cultureinfo]::InvariantCulture) + '/results'
            $unfiltered = Get-AdoLiveTopSkip -BaseUri $runBase -Query 'api-version=6.0&detailsToInclude=None' -Top 1000
            $results = @($unfiltered.Items)
            $missing = @()
            $outcomes = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            $groups = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            foreach ($result in $results) {
                $missing += Get-AdoLiveMissingField -Object $result -Names @('id')
                if (Test-AdoLiveProperty -Object $result -Name 'outcome') { [void] $outcomes.Add([string] $result.outcome) }
                if (Test-AdoLiveProperty -Object $result -Name 'resultGroupType') { [void] $groups.Add([string] $result.resultGroupType) }
            }
            $missing = @($missing | Sort-Object -Unique)
            # Unknown enumeration strings are untrusted and must never be printed.
            $known = @('Passed', 'Failed', 'Error', 'Timeout', 'Aborted', 'Inconclusive', 'NotExecuted', 'Blocked',
                'Warning', 'NotApplicable', 'NotImpacted', 'None', 'InProgress', 'Paused')
            $unknownOutcomes = @($outcomes | Where-Object { $known -notcontains $_ })
            $filteredCount = -1
            if ($results.Count -gt 0) {
                $filtered = Get-AdoLiveTopSkip -BaseUri $runBase `
                    -Query 'api-version=6.0&detailsToInclude=None&outcomes=Failed' -Top 1000
                $filteredCount = @($filtered.Items).Count
            }
            $rerunParents = @($results | Where-Object {
                (Test-AdoLiveProperty -Object $_ -Name 'resultGroupType') -and ([string] $_.resultGroupType) -eq 'Rerun' })
            $hiddenReruns = @($rerunParents | Where-Object { ([string] (Get-AdoLivePropertyValue $_ 'outcome')) -ne 'Failed' }).Count
            if ($results.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-20 RUN_HAS_NO_RESULTS' }
            elseif ($missing.Count -gt 0) { Write-AdoLiveResult "FAIL V-20 RESULT_FIELDS_MISSING $($missing -join ',')" }
            elseif ($unknownOutcomes.Count -gt 0) { Write-AdoLiveResult 'INCONCLUSIVE V-20 UNKNOWN_OUTCOME_PRESENT' }
            elseif (-not $unfiltered.Complete) { Write-AdoLiveResult 'INCONCLUSIVE V-20 PAGE_LIMIT_REACHED_FIELDS_AGREE' }
            elseif ($filteredCount -ge 0 -and -not $filtered.Complete) { Write-AdoLiveResult 'INCONCLUSIVE V-20 FILTERED_PAGE_LIMIT_REACHED' }
            elseif ($hiddenReruns -gt 0 -and $filteredCount -ge 0 -and @($filtered.Items | Where-Object { $_.id -in $rerunParents.id }).Count -lt $rerunParents.Count) {
                Write-AdoLiveResult "PASS V-20 FIELDS_AND_PAGING_AGREE_OUTCOMES_FILTER_HIDES_RERUN_GROUPS UNFILTERED=$($results.Count) FILTERED=$filteredCount"
            }
            elseif ($groups.Count -eq 0) { Write-AdoLiveResult "PASS V-20 FIELDS_AND_PAGING_AGREE_NO_GROUP_TYPES UNFILTERED=$($results.Count) FILTERED=$filteredCount" }
            else { Write-AdoLiveResult "PASS V-20 FIELDS_PAGING_AND_GROUP_TYPES_AGREE UNFILTERED=$($results.Count) FILTERED=$filteredCount" }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-20 CHECK_FAILED' }

    # V-21: TestResultGet detail field names and the testCase.id type.
    $detail = $null
    try {
        $failing = @($results | Where-Object { @('Failed', 'Error', 'Timeout', 'Aborted') -contains ([string] (Get-AdoLivePropertyValue $_ 'outcome')) })
        if ($failing.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-21 NO_FAILING_RESULT_IN_FIRST_RUN' }
        else {
            $detailUri = $projectBase + '/_apis/test/Runs/' + ([int] $runs[0].id).ToString([cultureinfo]::InvariantCulture) +
                '/results/' + ([int] $failing[0].id).ToString([cultureinfo]::InvariantCulture) +
                '?api-version=6.0&detailsToInclude=' + [uri]::EscapeDataString('Iterations,WorkItems,SubResults')
            $detail = (Invoke-AdoTestRequest -Uri $detailUri).Content | ConvertFrom-Json
            $expected = @('errorMessage', 'stackTrace', 'failureType', 'resolutionState', 'comment', 'computerName',
                'durationInMs', 'owner', 'runBy', 'priority', 'associatedBugs', 'failingSince', 'customFields')
            $absent = Get-AdoLiveMissingField -Object $detail -Names $expected
            $caseType = 'absent'
            if ((Test-AdoLiveProperty -Object $detail -Name 'testCase') -and $null -ne $detail.testCase) {
                if (Test-AdoLiveProperty -Object $detail.testCase -Name 'id') {
                    $caseType = if ($null -eq $detail.testCase.id) { 'null' }
                    elseif ($detail.testCase.id -is [string]) { 'string' }
                    elseif ($detail.testCase.id -is [ValueType]) { 'number' }
                    else { 'other' }
                }
            }
            if ($absent.Count -eq $expected.Count) { Write-AdoLiveResult 'INCONCLUSIVE V-21 NO_DETAIL_FIELDS_PRESENT' }
            elseif ($caseType -eq 'string') { Write-AdoLiveResult "PASS V-21 DETAIL_FIELDS_AGREE_TESTCASE_ID_STRING ABSENT=$($absent -join ',')" }
            elseif ($caseType -in @('absent', 'null')) { Write-AdoLiveResult 'INCONCLUSIVE V-21 OPTIONAL_TESTCASE_REFERENCE_ABSENT' }
            elseif ($caseType -eq 'number') { Write-AdoLiveResult 'INCONCLUSIVE V-21 NUMERIC_TESTCASE_REFERENCE_DOC_STRING_ASSUMPTION_DIFFERS' }
            else { Write-AdoLiveResult "FAIL V-21 TESTCASE_ID_TYPE_DIFFERS $caseType" }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-21 CHECK_FAILED' }

    # V-22: how in-task reruns and job or stage re-attempts are recorded, and any flaky metadata.
    try {
        $notes = [System.Collections.Generic.List[string]]::new()
        $rerunObserved = $false
        $reattemptObserved = $false
        $complete = $true
        if ($hasRerun) {
            $rerunListing = Get-AdoLiveBuildRunList -ProjectBase $projectBase -BuildId $rerunId
            $complete = $complete -and $rerunListing.Complete
            $rerunRuns = @($rerunListing.Items)
            $parents = 0
            foreach ($run in $rerunRuns) {
                $page = Get-AdoLiveTopSkip -BaseUri ($projectBase + '/_apis/test/Runs/' +
                    ([int] $run.id).ToString([cultureinfo]::InvariantCulture) + '/results') `
                    -Query 'api-version=6.0&detailsToInclude=None' -Top 1000
                $complete = $complete -and $page.Complete
                foreach ($parent in @($page.Items | Where-Object { (Get-AdoLivePropertyValue $_ 'resultGroupType') -eq 'rerun' })) {
                    $parents++
                    $retryDetail = (Invoke-AdoTestRequest -Uri ($projectBase + '/_apis/test/Runs/' +
                            ([int] $run.id).ToString([cultureinfo]::InvariantCulture) + '/results/' +
                            ([int] $parent.id).ToString([cultureinfo]::InvariantCulture) +
                            '?api-version=6.0&detailsToInclude=SubResults')).Content | ConvertFrom-Json
                    if (Test-AdoLiveRerunDetail $retryDetail) { $rerunObserved = $true }
                }
            }
            $notes.Add('RERUNBUILD_RUNS=' + $rerunRuns.Count.ToString([cultureinfo]::InvariantCulture) +
                ' RERUN_PARENTS=' + $parents.ToString([cultureinfo]::InvariantCulture))
        }
        if ($hasReattempt) {
            $reattemptListing = Get-AdoLiveBuildRunList -ProjectBase $projectBase -BuildId $reattemptId
            $complete = $complete -and $reattemptListing.Complete
            $reRuns = @($reattemptListing.Items)
            $reattemptObserved = Test-AdoLiveReattemptEvidence -Runs $reRuns
            $attempts = @($reRuns | Where-Object { @(Get-AdoLiveAttemptTuple $_ | Where-Object { $_ -gt 0 }).Count -gt 0 }).Count
            $notes.Add('REATTEMPTBUILD_RUNS=' + $reRuns.Count.ToString([cultureinfo]::InvariantCulture) +
                ' WITH_ATTEMPT=' + $attempts.ToString([cultureinfo]::InvariantCulture))
        }
        $note = if ($notes.Count -gt 0) { $notes -join ' ' } else { 'NO_DETAIL_OBSERVED' }
        if (-not $hasRerun -and -not $hasReattempt) { Write-AdoLiveResult "INCONCLUSIVE V-22 RETRY_BUILDS_REQUIRED $note" }
        elseif (-not $complete) { Write-AdoLiveResult "INCONCLUSIVE V-22 RETRY_PAGING_INCOMPLETE $note" }
        elseif ($rerunObserved -and $reattemptObserved) { Write-AdoLiveResult "PASS V-22 BOTH_RETRY_KINDS_OBSERVED $note" }
        else { Write-AdoLiveResult "INCONCLUSIVE V-22 BOTH_RETRY_KINDS_NOT_ESTABLISHED $note" }
    }
    catch { Write-AdoLiveResult 'FAIL V-22 CHECK_FAILED' }

    # V-23: attachment list routes and version, then one content download held in memory.
    try {
        if ($null -eq $detail) { Write-AdoLiveResult 'INCONCLUSIVE V-23 NO_DETAILED_RESULT' }
        else {
            $attachmentBase = $projectBase + '/_apis/test/Runs/' + ([int] $runs[0].id).ToString([cultureinfo]::InvariantCulture) +
                '/Results/' + ([int] $detail.id).ToString([cultureinfo]::InvariantCulture) + '/attachments'
            $list = @(((Invoke-AdoTestRequest -Uri ($attachmentBase + '?api-version=6.0-preview.1')).Content | ConvertFrom-Json).value)
            # Content is held in memory only; the length is compared with the listed size.
            function Test-AdoLiveContent {
                param([Parameter(Mandatory = $true)][object] $Item, [Parameter(Mandatory = $true)][AllowEmptyString()][string] $Query)
                $content = Invoke-AdoTestRequest -Accept 'application/octet-stream' -Uri ($attachmentBase + '/' +
                    ([int] $Item.id).ToString([cultureinfo]::InvariantCulture) + '?api-version=6.0-preview.1' + $Query)
                # The raw stream holds the received bytes whatever the declared media type.
                $length = [long] $content.RawContentStream.Length
                $size = Get-AdoLivePropertyValue $Item 'size'
                $declared = if ($null -ne $size) { [long] $size } else { -1 }
                return ($declared -lt 0 -or $length -eq $declared)
            }
            $subOk = 'none'
            if ((Test-AdoLiveProperty -Object $detail -Name 'subResults') -and $null -ne $detail.subResults -and
                @($detail.subResults).Count -gt 0) {
                $subId = ([int] @($detail.subResults)[0].id).ToString([cultureinfo]::InvariantCulture)
                $subList = @(((Invoke-AdoTestRequest -Uri ($attachmentBase + '?api-version=6.0-preview.1&testSubResultId=' + $subId)).Content |
                    ConvertFrom-Json).value)
                $subOk = 'ok/' + $subList.Count.ToString([cultureinfo]::InvariantCulture)
                # The exporter downloads sub-result content with the same testSubResultId parameter (§6.2).
                if ($subList.Count -gt 0) {
                    $subOk += if (Test-AdoLiveContent -Item $subList[0] -Query ('&testSubResultId=' + $subId)) { '/CONTENT_AGREES' } else { '/CONTENT_DIFFERS' }
                }
            }
            if ($list.Count -eq 0) { Write-AdoLiveResult "INCONCLUSIVE V-23 ROUTES_OK_NO_ATTACHMENTS SUBRESULT=$subOk" }
            else {
                $missing = Get-AdoLiveMissingField -Object $list[0] -Names @('id')
                # The download is addressed by the id, so a missing one is reported before it.
                if ($missing.Count -gt 0) { Write-AdoLiveResult "FAIL V-23 ATTACHMENT_FIELDS_MISSING $($missing -join ',')" }
                elseif (-not (Test-AdoLiveContent -Item $list[0] -Query '')) { Write-AdoLiveResult 'FAIL V-23 CONTENT_LENGTH_DIFFERS_FROM_SIZE' }
                elseif ($subOk.EndsWith('/CONTENT_DIFFERS')) { Write-AdoLiveResult "FAIL V-23 SUBRESULT_CONTENT_DIFFERS SUBRESULT=$subOk" }
                else { Write-AdoLiveResult "PASS V-23 ROUTES_FIELDS_AND_CONTENT_LENGTH_AGREE SUBRESULT=$subOk" }
            }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-23 CHECK_FAILED' }

    # V-24: storage plus automated name identify the same test across two builds of one definition.
    try {
        if ($null -eq $build -or $results.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-24 CURRENT_BUILD_RESULTS_REQUIRED' }
        else {
            $window = $projectBase + '/_apis/build/builds?api-version=6.0&definitions=' +
                ([int] $build.definition.id).ToString([cultureinfo]::InvariantCulture) +
                '&statusFilter=completed&queryOrder=finishTimeDescending&%24top=5'
            $queued = Get-AdoLivePropertyValue $build 'queueTime'
            if ($null -ne $queued) {
                $maxTime = ([datetimeoffset] $queued).ToUniversalTime().ToString('o', [cultureinfo]::InvariantCulture)
                $window += '&maxTime=' + [uri]::EscapeDataString($maxTime)
            }
            $earlier = @(((Invoke-AdoTestRequest -Uri $window).Content | ConvertFrom-Json).value |
                Where-Object { [int] $_.id -ne $buildId } | Select-Object -First 1)
            if ($earlier.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-24 SECOND_BUILD_REQUIRED' }
            else {
                $current = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
                foreach ($result in $results) {
                    $name = [string] (Get-AdoLivePropertyValue $result 'automatedTestName')
                    if ([string]::IsNullOrEmpty($name)) { continue }
                    $storage = [string] (Get-AdoLivePropertyValue $result 'automatedTestStorage')
                    [void] $current.Add(($storage.ToLowerInvariant() + '|' + $name))
                }
                $matched = 0
                $total = 0
                $earlierRuns = Get-AdoLiveBuildRunList -ProjectBase $projectBase -BuildId ([int] $earlier[0].id)
                $historyComplete = $earlierRuns.Complete
                foreach ($run in @($earlierRuns.Items)) {
                    $page = Get-AdoLiveTopSkip -BaseUri ($projectBase + '/_apis/test/Runs/' +
                        ([int] $run.id).ToString([cultureinfo]::InvariantCulture) + '/results') `
                        -Query 'api-version=6.0&detailsToInclude=None' -Top 1000
                    $historyComplete = $historyComplete -and $page.Complete
                    foreach ($result in @($page.Items)) {
                        $name = [string] (Get-AdoLivePropertyValue $result 'automatedTestName')
                        if ([string]::IsNullOrEmpty($name)) { continue }
                        $storage = [string] (Get-AdoLivePropertyValue $result 'automatedTestStorage')
                        $total++
                        if ($current.Contains(($storage.ToLowerInvariant() + '|' + $name))) { $matched++ }
                    }
                }
                if (-not $historyComplete) { Write-AdoLiveResult 'INCONCLUSIVE V-24 HISTORY_PAGING_INCOMPLETE' }
                elseif ($total -eq 0 -or $current.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-24 AUTOMATED_RESULTS_REQUIRED_IN_BOTH_BUILDS' }
                elseif ($matched -eq 0) { Write-AdoLiveResult 'FAIL V-24 NO_IDENTITY_MATCHED_ACROSS_BUILDS' }
                else { Write-AdoLiveResult "PASS V-24 IDENTITIES_MATCH_ACROSS_BUILDS MATCHED=$matched OF=$total" }
            }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-24 CHECK_FAILED' }

    # V-30: the bug lookup added in 0.4.0. The Bug category, the state categories of its first type
    # from the 6.0-preview.1 states route, a Test Case read with relations, then the installed
    # module's own lookup for this build. Type names, states and titles are never printed.
    try {
        $category = (Invoke-AdoTestRequest -Uri ($projectBase + '/_apis/wit/workitemtypecategories/Microsoft.BugCategory?api-version=6.0')).Content |
            ConvertFrom-Json
        $types = @(@(Get-AdoLivePropertyValue $category 'workItemTypes') | ForEach-Object { [string] (Get-AdoLivePropertyValue $_ 'name') } |
            Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
        $stateCount = 0
        $unknownCategories = 0
        if ($types.Count -gt 0) {
            $statesUri = $projectBase + '/_apis/wit/workitemtypes/' + [uri]::EscapeDataString($types[0]) + '/states?api-version=6.0-preview.1'
            foreach ($state in @(((Invoke-AdoTestRequest -Uri $statesUri).Content | ConvertFrom-Json).value)) {
                $stateCount++
                # Category names are the documented enumeration, so only its members count as known.
                if ([string] (Get-AdoLivePropertyValue $state 'category') -notin @('Proposed', 'InProgress', 'Resolved', 'Completed', 'Removed')) {
                    $unknownCategories++
                }
            }
        }
        $caseId = 0
        $relations = 'NO_TESTCASE'
        $reference = if ($null -ne $detail) { Get-AdoLivePropertyValue $detail 'testCase' } else { $null }
        if ([int]::TryParse([string] (Get-AdoLivePropertyValue $reference 'id'), [ref] $caseId) -and $caseId -gt 0) {
            $body = '{"ids":[' + $caseId.ToString([cultureinfo]::InvariantCulture) + '],"errorPolicy":"omit","$expand":"relations"}'
            $read = @(((Invoke-AdoTestBatch -Body $body).Content | ConvertFrom-Json).value | Where-Object { $null -ne $_ })
            $links = @($read | ForEach-Object { @(Get-AdoLivePropertyValue $_ 'relations') } | Where-Object {
                    ([string] (Get-AdoLivePropertyValue $_ 'url')) -match '/_apis/wit/workItems/[0-9]+$' })
            $relations = if ($read.Count -eq 0) { 'TESTCASE_UNREADABLE' } else { 'WORKITEM_LINKS=' + $links.Count.ToString([cultureinfo]::InvariantCulture) }
        }
        $set = Get-AdoBuildTestFailure -BuildId $buildId -HistoryCount 1 -WarningAction SilentlyContinue
        # The module leaves closed bugs out, so BUGS counts the open and the unread ones.
        $bugs = @($set.Failures | ForEach-Object { $_.Bugs })
        $reportedBugs = $bugs
        $codes = @($set.Diagnostics | ForEach-Object Code)
        $counts = [ordered]@{
            TYPES = $types.Count; STATES = $stateCount; TESTS = @($set.Failures).Count; BUGS = $bugs.Count
            OPEN = @($bugs | Where-Object IsOpen).Count; LINKED = @($bugs | Where-Object IsLinkedToTestCase).Count
            LOOKUP_FAILED = @($codes | Where-Object { $_ -eq 'BugLookupFailed' }).Count
            METADATA_UNAVAILABLE = @($codes | Where-Object { $_ -eq 'BugMetadataUnavailable' }).Count
            UNRESOLVED = @($codes | Where-Object { $_ -eq 'UnresolvedBug' }).Count
        }
        $note = (@($counts.GetEnumerator() | ForEach-Object { $_.Key + '=' + ([int] $_.Value).ToString([cultureinfo]::InvariantCulture) }) + $relations) -join ' '
        if ($types.Count -eq 0) { Write-AdoLiveResult "FAIL V-30 BUG_CATEGORY_EMPTY $note" }
        elseif ($stateCount -eq 0 -or $unknownCategories -gt 0) { Write-AdoLiveResult "FAIL V-30 STATE_CATEGORIES_DIFFER UNKNOWN=$unknownCategories $note" }
        elseif ($counts.LOOKUP_FAILED -gt 0 -or $counts.METADATA_UNAVAILABLE -gt 0) { Write-AdoLiveResult "FAIL V-30 MODULE_LOOKUP_DEGRADED $note" }
        elseif ($counts.BUGS -eq 0) { Write-AdoLiveResult "INCONCLUSIVE V-30 NO_BUGS_ON_REPORTED_TESTS $note" }
        else { Write-AdoLiveResult "PASS V-30 BUG_ROUTES_AND_LOOKUP_AGREE $note" }
    }
    catch { Write-AdoLiveResult 'FAIL V-30 CHECK_FAILED' }

    # V-37: the two bug fields added in 0.9.15. The bug lookup runs inside the cmdlet, where the raw
    # response is not visible, so this check sends its own projected request for the bugs the module
    # reported, with the nine-field list the resolver uses, and compares what came back with what
    # the module produced for the same IDs. Only counts, shape names and verdict codes are printed:
    # no identity, no date, no title.
    try {
        # Only bugs the module read whole: a bug that never came back has no fields to compare, and
        # counting it would read a degraded lookup, which V-30 already reports, as a field difference.
        $moduleIds = @(@($reportedBugs | Where-Object { $_.IsResolved } | ForEach-Object { [int] $_.Id }) |
                Where-Object { $_ -gt 0 } | Sort-Object -Unique)
        $requested = @(@($moduleIds) + @(if ($hasAssignedBug) { $assignedBugId } else { @() }) | Sort-Object -Unique)
        if ($moduleIds.Count -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-37 NO_BUGS_ON_REPORTED_TESTS' }
        else {
            $projection = @('System.Id', 'System.Title', 'System.State', 'System.WorkItemType', 'System.TeamProject',
                'System.CreatedDate', 'System.AssignedTo', 'System.Tags', 'Microsoft.VSTS.Common.ClosedDate')
            # In batches of at most 200 IDs, as the module reads bugs: the server refuses a larger one.
            $fieldList = ((@($projection | ForEach-Object { '"' + $_ + '"' })) -join ',')
            $returned = @(for ($offset = 0; $offset -lt $requested.Count; $offset += 200) {
                    $chunk = @($requested[$offset..([Math]::Min($offset + 200, $requested.Count) - 1)])
                    $body = '{"ids":[' + ((@($chunk | ForEach-Object { $_.ToString([cultureinfo]::InvariantCulture) })) -join ',') +
                        '],"fields":[' + $fieldList + '],"errorPolicy":"omit"}'
                    @(((Invoke-AdoTestBatch -Body $body).Content | ConvertFrom-Json).value | Where-Object { $null -ne $_ })
                })
            $evidence = Get-AdoLiveBugFieldEvidence -Item $returned -CountedId $moduleIds -AssignedId $(if ($hasAssignedBug) { $assignedBugId } else { 0 })
            $module = @($reportedBugs | Where-Object { $moduleIds -contains [int] $_.Id } | Sort-Object -Property Id -Unique)
            $moduleCreated = @($module | Where-Object { $null -ne $_.CreatedDate }).Count
            $moduleAssigned = @($module | Where-Object { $null -ne $_.AssignedTo }).Count
            $counts = [ordered]@{
                REQUESTED = $requested.Count; COUNTED = $evidence.Returned
                CREATED_DATE = $evidence.CreatedDate; ASSIGNED_TO = $evidence.AssignedTo
                MODULE_CREATED_DATE = $moduleCreated; MODULE_ASSIGNED_TO = $moduleAssigned
                UNKNOWN_SHAPES = $evidence.Unknown
            }
            $shapes = if ($evidence.Shape.Count -gt 0) { ($evidence.Shape) -join ',' } else { 'NONE' }
            Write-AdoLiveResult ('NOTE V-37 BUG_FIELDS ' + (Format-AdoLiveCounts -Counts $counts) + ' SHAPES=' + $shapes)
            $named = $hasAssignedBug -and $evidence.AssignedReturned
            if ($evidence.Returned -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-37 NO_BUGS_ON_REPORTED_TESTS' }
            elseif ($evidence.CreatedDate -lt $evidence.Returned) { Write-AdoLiveResult 'FAIL V-37 CREATED_DATE_ABSENT' }
            elseif ($evidence.Unknown -gt 0) {
                Write-AdoLiveResult ('FAIL V-37 ASSIGNED_TO_SHAPE_UNKNOWN=' + $evidence.Unknown.ToString([cultureinfo]::InvariantCulture))
            }
            elseif ($named -and -not $evidence.AssignedPresent) { Write-AdoLiveResult 'FAIL V-37 ASSIGNED_TO_OMITTED' }
            elseif ($moduleCreated -ne $evidence.CreatedDate -or $moduleAssigned -ne $evidence.AssignedTo) {
                Write-AdoLiveResult 'FAIL V-37 MODULE_COUNTS_DIFFER'
            }
            # Nothing came back assigned and no known assigned bug was named: the field may be
            # omitted or nobody may be assigned, and the two cannot be told apart.
            elseif (-not $named -and $evidence.AssignedTo -eq 0) { Write-AdoLiveResult 'INCONCLUSIVE V-37 NO_ASSIGNED_BUG' }
            else { Write-AdoLiveResult 'PASS V-37 BUG_FIELDS_PRESENT_AND_SHAPED' }
        }
    }
    catch { Write-AdoLiveResult 'FAIL V-37 CHECK_FAILED' }

    # S5-10 also requires the manual acceptance run in plan section 8.
    if ($checkStates.Contains('FAIL')) { exit 1 }
    if ($checkStates.Contains('INCONCLUSIVE')) { exit 2 }
    exit 0
}
catch {
    foreach ($item in $items) { Write-AdoLiveResult "FAIL $item CHECK_FAILED" }
    exit 1
}
finally {
    if (Get-Command -Name Disconnect-Ado -ErrorAction SilentlyContinue) { Disconnect-Ado | Out-Null }
}
