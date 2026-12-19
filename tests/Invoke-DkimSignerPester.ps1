# Runs the DkimSigner Pester tests in Windows PowerShell. The configuration library is .NET Framework 4.8.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Root,
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'
$pester = Get-Module -ListAvailable Pester |
    Where-Object { $_.Version -ge [version]'5.0.0' } |
    Sort-Object Version -Descending |
    Select-Object -First 1
if (-not $pester) { throw 'Pester 5 or later is required to test the PowerShell commands.' }

Import-Module $pester.Path -Force
$env:DKIM_TEST_CONFIGURATION = $Configuration
$pesterConfig = New-PesterConfiguration
$pesterConfig.Run.Path = Join-Path $Root 'tests\DkimSigner.Commands.Tests.ps1'
$pesterConfig.Run.Exit = $false
$pesterConfig.Output.Verbosity = 'Detailed'
$pesterConfig.TestResult.Enabled = $true
$pesterConfig.TestResult.OutputFormat = 'NUnitXml'
$pesterConfig.TestResult.OutputPath = Join-Path $Root 'testresults\pester-results.xml'
$pesterResult = Invoke-Pester -Configuration $pesterConfig
if ($pesterResult.FailedCount -gt 0) {
    throw "Pester tests failed ($($pesterResult.FailedCount) failed)."
}
