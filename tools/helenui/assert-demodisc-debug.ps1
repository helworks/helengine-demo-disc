[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$RecognitionResultPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

try {
    $result = Get-Content -LiteralPath $RecognitionResultPath -Raw | ConvertFrom-Json
    $states = $result.PSObject.Properties['variable_states']
    if ($null -eq $states -or $states.Value -isnot [array]) {
        throw 'HelenUI recognition result must contain the variable_states array.'
    }
    $matches = @($states.Value | Where-Object { $_.variable_id -ceq 'demodisc-build-mode' })
    if ($matches.Count -ne 1) {
        throw 'HelenUI must report exactly one demodisc-build-mode variable.'
    }
    $state = $matches[0]
    if ($state.matched -isnot [bool] -or -not $state.matched -or $state.status -cne 'matched' -or $state.value -cne 'DEBUG') {
        throw 'DEBUG was not confirmed by HelenUI. Missing evidence does not prove Release.'
    }
    Write-Output 'PASS: DEBUG confirmed by the DemoDisc HelenUI profile.'
    exit 0
} catch {
    [Console]::Error.WriteLine("FAIL: $($_.Exception.Message)")
    exit 1
}