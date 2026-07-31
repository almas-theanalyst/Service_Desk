<#
.SYNOPSIS
    Runs both test suites with coverage and fails below the line threshold.

.DESCRIPTION
    The threshold in coverage.runsettings is not enforced by the XPlat collector
    — a run at 91% passes a bar set to 99% without a word. A gate that does not
    gate is worse than none, because it reads as a guarantee in the build log.
    So the report is parsed here and the exit code is set from it.

    Both suites are measured into one report. Measuring only the integration
    tests understates coverage of the pure logic — the OData converters, the
    alert evaluator, the custom-field validator — which the unit tests own.

.PARAMETER Threshold
    Minimum combined line coverage, as a percentage. Defaults to 96 — the measured floor, ratcheted up as it rises.

.EXAMPLE
    ./tools/Check-Coverage.ps1
    ./tools/Check-Coverage.ps1 -Threshold 92
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 100)]
    [int] $Threshold = 96
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$settings = Join-Path $repositoryRoot 'coverage.runsettings'
$results = Join-Path $repositoryRoot 'artifacts/coverage'

if (Test-Path $results) {
    Remove-Item $results -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $results | Out-Null

$projects = @(
    Join-Path $repositoryRoot 'tests/AMS.UnitTests/AMS.UnitTests.csproj'
    Join-Path $repositoryRoot 'tests/AMS.IntegrationTests/AMS.IntegrationTests.csproj'
)

foreach ($project in $projects) {
    Write-Host "Running $(Split-Path -Leaf $project)..." -ForegroundColor Cyan

    dotnet test $project --settings $settings --results-directory $results --nologo

    if ($LASTEXITCODE -ne 0) {
        Write-Error "Tests failed in $project."
    }
}

$reports = Get-ChildItem -Path $results -Recurse -Filter 'coverage.cobertura.xml'

if ($reports.Count -eq 0) {
    Write-Error 'No coverage report was produced.'
}

# Merged by file and line number, not summed. Both suites measure the same
# AMS.Api assembly, so adding the two reports together counts every source line
# twice — once as covered by the suite that exercises it and once as uncovered
# by the suite that does not. That reads as roughly half the real figure, which
# is exactly the kind of number that gets a threshold quietly lowered.
$hitsByLine = @{}

foreach ($report in $reports) {
    [xml] $document = Get-Content -Path $report.FullName

    foreach ($class in $document.SelectNodes('//class')) {
        $file = $class.filename

        foreach ($line in $class.SelectNodes('.//line')) {
            $key = "$file|$($line.number)"

            if (-not $hitsByLine.ContainsKey($key) -or $hitsByLine[$key] -eq 0) {
                $hitsByLine[$key] = [int] $line.hits
            }
        }
    }
}

$total = $hitsByLine.Count
$covered = 0

foreach ($hits in $hitsByLine.Values) {
    if ($hits -gt 0) {
        $covered++
    }
}

if ($total -eq 0) {
    Write-Error 'The coverage report contains no lines, which means the filters excluded everything.'
}

$percent = [math]::Round(100.0 * $covered / $total, 2)

Write-Host ''
Write-Host "Line coverage: $percent% ($covered of $total lines), threshold $Threshold%." -ForegroundColor Cyan

if ($percent -lt $Threshold) {
    Write-Error "Coverage $percent% is below the $Threshold% threshold."
}

Write-Host 'Coverage gate passed.' -ForegroundColor Green
