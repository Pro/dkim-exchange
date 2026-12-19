<#
.SYNOPSIS
    Builds and tests the solution and, for Release, creates the release zips.

.DESCRIPTION
    Used by both local builds and the GitHub Actions workflow. Needs Visual Studio 2022 or its
    Build Tools, the .NET Framework 4.8 targeting pack and the .NET SDK (to run the tests).

    Earlier output is removed first, so files from older dependency versions can't end up in the zips.
    After the build, MSTest and Pester run unless -SkipTests is set. Pester 5 tests the PowerShell commands.
    A Release build creates in -OutputPath:
      dkim-exchange-<version>.zip      DkimSigner PowerShell module folder, with the agent, configuration libraries, and CycloneDX SBOM inside it

.EXAMPLE
    .\build\build.ps1
    .\build\build.ps1 -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\dist'),
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# MSBuild from the PATH (GitHub Actions, developer prompt), otherwise from Visual Studio
$msbuild = (Get-Command msbuild.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $msbuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' |
            Select-Object -First 1
    }
}
if (-not $msbuild) { throw 'MSBuild was not found. Install Visual Studio 2022 or its Build Tools.' }

foreach ($project in 'src\Configuration.DkimSigner.Cli', 'src\Exchange.DkimSigner', 'tests\DkimSigner.Tests') {
    $bin = Join-Path $root "$project\bin\$Configuration"
    if (Test-Path $bin) { Remove-Item $bin -Recurse -Force }
}

Write-Host "Building $Configuration with $msbuild"
& $msbuild (Join-Path $root 'DkimSigner.sln') -restore -t:Rebuild "-p:Configuration=$Configuration" -m -v:minimal -nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit code $LASTEXITCODE)." }

if (-not $SkipTests) {
    & dotnet test (Join-Path $root "tests\DkimSigner.Tests\bin\$Configuration\DkimSigner.Tests.dll") `
        --logger 'trx;LogFileName=results.trx' --logger 'console;verbosity=normal' `
        --results-directory (Join-Path $root 'testresults')
    if ($LASTEXITCODE -ne 0) { throw "Tests failed (exit code $LASTEXITCODE)." }

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tests\Invoke-DkimSignerPester.ps1') `
        -Root $root -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Pester tests failed (exit code $LASTEXITCODE)." }
}

if ($Configuration -eq 'Release') {
    & (Join-Path $PSScriptRoot 'package.ps1') -OutputPath $OutputPath
}
