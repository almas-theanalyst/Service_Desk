<#
.SYNOPSIS
    Runs the web test suite with coverage and fails below the threshold.

.DESCRIPTION
    The mirror of tools/Check-Coverage.ps1, so both halves of the system are
    gated through one kind of door.

    Unlike the backend gate, the threshold here is a *ratchet rather than a
    target*. It sits at the currently measured floor, not at the 90% the
    backend holds, because most screens still have no component spec. A gate
    set above reality is a gate somebody switches off; one set at the floor
    stops the number going backwards while the specs are written.

    Raise the numbers in angular.json as specs land. The target is 90 lines.

.PARAMETER Threshold
    Overrides the line threshold for a one-off check.

.EXAMPLE
    ./tools/Check-WebCoverage.ps1
    ./tools/Check-WebCoverage.ps1 -Threshold 75
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 100)]
    [int] $Threshold = 0
)

$ErrorActionPreference = 'Stop'

$web = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/Web'

Push-Location $web

try {
    $arguments = @('test', '--watch=false', '--coverage')

    if ($Threshold -gt 0) {
        # The builder reads thresholds from angular.json, so a one-off override
        # goes through the CLI rather than by editing the file.
        $arguments += "--coverage-thresholds.lines=$Threshold"
    }

    Write-Host 'Running the web suite with coverage...' -ForegroundColor Cyan

    # Windows PowerShell turns anything a native command writes to stderr into
    # an ErrorRecord, and with ErrorActionPreference set to Stop that aborts the
    # run on a harmless sourcemap warning. The exit code is the only honest
    # signal here, so the preference is relaxed just around the call.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'

    try {
        & npx ng @arguments
    }
    finally {
        $ErrorActionPreference = $previous
    }

    if ($LASTEXITCODE -ne 0) {
        Write-Error 'The web coverage gate failed.'
    }

    Write-Host 'Web coverage gate passed.' -ForegroundColor Green
}
finally {
    Pop-Location
}
