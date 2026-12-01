BeforeAll {
    Set-StrictMode -Version 2.0
    $ErrorActionPreference = 'Stop'
    Import-Module -Name $env:ADOTOOLKIT_MODULE_MANIFEST -Force
    . (Join-Path $PSScriptRoot 'Support/FakeAdoServer.ps1')
    $previousConfig = $env:ADOTOOLKIT_CONFIG_PATH
    $env:ADOTOOLKIT_CONFIG_PATH = Join-Path $TestDrive 'config.json'
    function Get-TestRunFixture {
        param([Parameter(Mandatory = $true)][string] $Name)
        Get-Content -LiteralPath (Join-Path $PSScriptRoot "../Fixtures/TestRuns/$Name") -Raw -Encoding utf8
    }
    $script:EmptyPage = '{"count":0,"value":[]}'
    # Build 401 with -HistoryCount 3, one request at a time: the build, its two runs and their failed
    # results, the Test Case and bug reads, then the window and builds 400 and 399. Totals fails now
    # with another error than in build 400; AddsItem passed in 400 and failed in 399 with another
    # error than now.
    function Get-HistoryRetrievalResponses {
        @(
            @{ Body = Get-TestRunFixture 'build-401.json' }
            @{ Body = Get-TestRunFixture 'runs-two.json' }
            @{ Body = $script:EmptyPage }
            @{ Body = Get-TestRunFixture 'results-run-201.json' }
            @{ Body = Get-TestRunFixture 'results-run-202.json' }
            @{ Body = Get-TestRunFixture 'result-detail-202-11.json' }
            @{ Body = Get-TestRunFixture 'result-detail-201-1.json' }
            @{ Body = Get-TestRunFixture 'attachments-empty.json' }
            @{ Body = Get-TestRunFixture 'attachments-result.json' }
            @{ Body = Get-TestRunFixture 'workitems-testcases.json' }
            @{ Body = Get-TestRunFixture 'workitems-bugs.json' }
            @{ Body = Get-TestRunFixture 'workitemtype-states-bug.json' }
            @{ Body = Get-TestRunFixture 'builds-history.json' }
            @{ Body = Get-TestRunFixture 'runs-history-400.json' }
            @{ Body = $script:EmptyPage }
            @{ Body = Get-TestRunFixture 'results-history-400.json' }
            @{ Body = Get-TestRunFixture 'runs-history-399.json' }
            @{ Body = $script:EmptyPage }
            @{ Body = Get-TestRunFixture 'results-history-399.json' }
        )
    }
    # Reporting, when given, is the body of reporting.
    function Set-SequentialConfiguration {
        param([string] $Reporting)
        $reportingSection = if ($Reporting) { ',"reporting":{' + $Reporting + '}' } else { '' }
        Set-Content -LiteralPath $env:ADOTOOLKIT_CONFIG_PATH -Encoding utf8 -Value ('{"schemaVersion":1,"testResults":{"maximumConcurrentRequests":1}' + $reportingSection + '}')
    }
    # A set made by hand, as a script would make one, without history: one failed test and, with
    # -Flaky, one that failed and then passed. Message replaces the failed test's message, and
    # DefinitionId the ID of the build's definition.
    function New-HandMadeSet {
        param([switch] $Flaky, [string] $Message = 'Cart is empty', [int] $DefinitionId = 7)
        $collection = [Uri] 'https://ado.example.test/Collection'
        $project = 'Synthetic Web'
        $buildUrl = [Uri] 'https://ado.example.test/Collection/Synthetic%20Web/_build/results?buildId=501'
        function New-Attempt([int] $Number, [string] $Message) {
            [AdoToolkit.Core.TestRuns.AdoTestAttempt]@{
                Number = $Number; RunId = 601; ResultId = 10 + $Number; Outcome = $(if ($Message) { 'Failed' } else { 'Passed' })
                OutcomeClass = $(if ($Message) { 'Failure' } else { 'Pass' }); ErrorMessage = $Message
                StackTrace = '   at Synthetic.Shop.CartTests.Run() in C:\agent\_work\1\s\CartTests.cs:line 12'
            }
        }
        $failures = @(
            [AdoToolkit.Core.TestRuns.AdoTestFailure]@{
                Ordinal = 1; Classification = 'Failed'; TestName = 'Synthetic.Shop.CartTests.AddItem'; ShortName = 'AddItem'; CollectionUri = $collection
                Attempts = [AdoToolkit.Core.TestRuns.AdoTestAttempt[]] @(New-Attempt 1 $Message)
            }
            if ($Flaky) {
                [AdoToolkit.Core.TestRuns.AdoTestFailure]@{
                    Ordinal = 2; Classification = 'Flaky'; TestName = 'Synthetic.Shop.CartTests.Remove'; ShortName = 'Remove'; CollectionUri = $collection
                    Attempts = [AdoToolkit.Core.TestRuns.AdoTestAttempt[]] @((New-Attempt 1 'Item not removed'), (New-Attempt 2 $null))
                }
            }
        )
        $summary = [AdoToolkit.Core.TestRuns.AdoBuildTestSummary]@{ BuildId = 501; BuildNumber = '20261130.1'; IsCurrent = $true; IsAvailable = $true; WebUrl = $buildUrl }
        [AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet]@{
            Build = [AdoToolkit.Core.Builds.AdoBuild]@{
                Id = 501; BuildNumber = '20261130.1'; TeamProject = $project; CollectionUri = $collection; WebUrl = $buildUrl
                Definition = [AdoToolkit.Core.Builds.AdoBuildDefinitionRef]@{ Id = $DefinitionId; Name = 'Synthetic UI tests' }
            }
            Runs = [AdoToolkit.Core.TestRuns.AdoTestRun[]] @([AdoToolkit.Core.TestRuns.AdoTestRun]@{
                Id = 601; Name = 'Synthetic UI tests'; BuildId = 501; State = 'Completed'; TeamProject = $project; CollectionUri = $collection
            })
            Summary = $summary; History = [AdoToolkit.Core.TestRuns.AdoBuildTestSummary[]] @($summary)
            Failures = [AdoToolkit.Core.TestRuns.AdoTestFailure[]] $failures; RetrievedAt = [DateTimeOffset]::UtcNow; CollectionUri = $collection
        }
    }
}

AfterAll { $env:ADOTOOLKIT_CONFIG_PATH = $previousConfig }

Describe 'Errors of a failed-test set' {
    AfterEach { Disconnect-Ado }

    It 'lists the errors of a piped set in By error order, then the errors of earlier builds that it is without' {
        Set-SequentialConfiguration
        $server = Start-FakeAdoServer -Responses (Get-HistoryRetrievalResponses)
        try {
            Connect-Ado -CollectionUrl $server.Uri -Project 'Équipe Web' -WarningAction SilentlyContinue | Out-Null
            $set = Get-AdoBuildTestFailure -BuildId 401 -HistoryCount 3 -WarningAction SilentlyContinue
            $sent = $server.Requests.Count
            $errors = @($set | Get-AdoBuildTestError)
            # The set holds everything: no request is sent.
            $server.Requests.Count | Should -Be $sent
            $errors.Count | Should -Be 4
            $errors[0] | Should -BeOfType ([AdoToolkit.Core.Reporting.Errors.AdoBuildTestError])
            $errors.Trend | Should -Be @('New', 'New', 'Fixed', 'Fixed')
            $errors.BuildId | Should -Be @(401, 401, 401, 401)
            $errors[0].Tests | Should -Be @('Contoso.Orders.Tests.OrderTests.Totals')
            $errors[0].Message | Should -Be 'Expected total 19,99 but found 19.99.'
            $errors[0].Signature | Should -Match '^e1-[0-9a-f]{16}$'
            $errors[0].Signatures | Should -Be @($errors[0].Signature)
            $errors[0].Kind | Should -Be 'Specific'
            $errors[0].KnownIssueStatus | Should -Be 'None'
            $errors[0].History.BuildId | Should -Be @(399, 400, 401)
            $errors[0].History.Presence | Should -Be @('Unknown', 'Absent', 'Present')
            # AddsItem's bug tracks it without naming its error.
            $errors[1].Tests | Should -Be @('Contoso.Web.Tests.CartTests.AddsItem')
            $errors[1].KnownIssueStatus | Should -Be 'Tracked'
            $errors[1].KnownIssues.Id | Should -Be @(2001)
            $errors[1].PrimaryTestCount | Should -Be 1
            # The errors of earlier builds: each test now fails with another error.
            $errors[2].Message | Should -Be 'Expected 19,99.'
            $errors[2].Tests | Should -Be @('Contoso.Orders.Tests.OrderTests.Totals')
            ($errors[2].FirstSeenBuild, $errors[2].LastSeenBuild) | Should -Be @(400, 400)
            $errors[2].PrimaryTestCount | Should -Be 0
            $errors[3].Message | Should -Be 'Cart count was 0 after adding an item'
            $errors[3].LastSeenBuild | Should -Be 399
            $errors[3].History.Presence | Should -Be @('Present', 'Absent', 'Absent')
        }
        finally { Stop-FakeAdoServer -Server $server }
    }

    It 'names a known issue from the configuration of now, a work item that the set did not read as a link' {
        Set-SequentialConfiguration
        $server = Start-FakeAdoServer -Responses (Get-HistoryRetrievalResponses)
        try {
            Connect-Ado -CollectionUrl $server.Uri -Project 'Équipe Web' -WarningAction SilentlyContinue | Out-Null
            $set = Get-AdoBuildTestFailure -BuildId 401 -HistoryCount 3 -WarningAction SilentlyContinue
            # The map changes after the set was gathered; an entry of another collection names nothing.
            $entries = '"knownIssues":[{"collectionUrl":"' + $set.CollectionUri.AbsoluteUri + '","workItem":4600,"patterns":["Expected total*"]},' +
                '{"collectionUrl":"https://ado.example.test/Other","workItem":4700,"patterns":["*"]}]'
            Set-SequentialConfiguration -Reporting $entries
            $errors = @($set | Get-AdoBuildTestError)
            $errors[0].KnownIssueStatus | Should -Be 'Known'
            $errors[0].KnownIssues.Id | Should -Be @(4600)
            $errors[0].KnownIssues[0].IsOpen | Should -BeNullOrEmpty
            $errors[0].KnownIssues[0].WebUrl.AbsoluteUri | Should -Match '/_workitems/edit/4600$'
            $errors[1].KnownIssueStatus | Should -Be 'Tracked'
        }
        finally { Stop-FakeAdoServer -Server $server }
    }

    It 'reads a set made by hand, and leaves flaky tests out unless -IncludeFlaky is given' {
        Set-SequentialConfiguration
        $set = New-HandMadeSet -Flaky
        $errors = @(Get-AdoBuildTestError -InputObject $set)
        $errors.Count | Should -Be 1
        $errors[0].Message | Should -Be 'Cart is empty'
        $errors[0].Trend | Should -Be 'Unknown'
        $errors[0].History.Count | Should -Be 0
        $errors[0].TeamProject | Should -Be 'Synthetic Web'
        $flaky = @($set | Get-AdoBuildTestError -IncludeFlaky)
        $flaky.Count | Should -Be 2
        $flaky.Message | Should -Contain 'Item not removed'
    }

    It 'shows an error as a table of its trend, known issues, counts and first line' {
        Set-SequentialConfiguration
        $set = New-HandMadeSet
        $table = @((($set | Get-AdoBuildTestError | Out-String -Width 200) -split "`r?`n") | Where-Object { $_.Trim() })
        $table[0] | Should -Match '^\s*Trend\s+KnownIssueStatus\s+KnownIssues\s+PrimaryTestCount\s+TestCount\s+Message\s*$'
        $table[2] | Should -Match '^\s*Unknown\s+None\s+1\s+1\s+Cart is empty\s*$'
        # After MSTest's line that names the test, the table shows the line that names the error.
        $wrapped = New-HandMadeSet -Message "Test method Synthetic.Shop.CartTests.AddItem threw exception: `r`nSystem.InvalidOperationException: Cart is empty`r`n"
        $row = @((($wrapped | Get-AdoBuildTestError | Out-String -Width 200) -split "`r?`n") | Where-Object { $_.Trim() })[2]
        $row | Should -Match '\s1\s+System\.InvalidOperationException: Cart is empty\s*$'
    }

    It 'reports a set without its build as incomplete input' {
        Set-SequentialConfiguration
        $set = New-HandMadeSet
        $broken = [AdoToolkit.Core.TestRuns.AdoBuildTestFailureSet]@{ Summary = $set.Summary; RetrievedAt = $set.RetrievedAt; CollectionUri = $set.CollectionUri }
        { $broken | Get-AdoBuildTestError -ErrorAction Stop } | Should -Throw -ErrorId 'AdoRequest,AdoToolkit.GetAdoBuildTestErrorCommand'
    }

    # A set made by hand with an absent integer identifier reached Core as 0 and failed there with a
    # terminating ArgumentOutOfRangeException, in English, that abandoned the rest of the pipeline.
    It 'reports a set whose definition has no ID as incomplete input, and reads the next set' {
        Set-SequentialConfiguration
        $sets = @((New-HandMadeSet -DefinitionId 0), (New-HandMadeSet))
        $errors = @($sets | Get-AdoBuildTestError -ErrorAction SilentlyContinue -ErrorVariable failed)
        $errors.Count | Should -Be 1
        $failed.Count | Should -Be 1
        $failed[0].FullyQualifiedErrorId | Should -Be 'AdoRequest,AdoToolkit.GetAdoBuildTestErrorCommand'
        [string] $failed[0] | Should -Match '\bBuild\.Definition\.Id\b'
        # Export-AdoBuildTestFailure checks it too, and writes the report of the next set.
        $folder = Join-Path $TestDrive 'definition'
        $reports = @($sets | Export-AdoBuildTestFailure -Path $folder -ErrorAction SilentlyContinue -ErrorVariable exportFailed)
        $exportFailed.Count | Should -Be 1
        $exportFailed[0].FullyQualifiedErrorId | Should -Be 'AdoRequest,AdoToolkit.ExportAdoBuildTestFailureCommand'
        $reports.Count | Should -Be 1
        $reports[0].Exists | Should -BeTrue
    }
}
