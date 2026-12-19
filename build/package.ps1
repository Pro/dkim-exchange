<#
.SYNOPSIS
    Packages an existing Release build into the release zip. build.ps1 runs this for you.

.DESCRIPTION
    Creates in -OutputPath:
      dkim-exchange-<version>.zip      DkimSigner PowerShell module, with the agent and configuration libraries inside it
      SHA256SUMS.txt                   hash of that zip

    The zip also contains a CycloneDX SBOM, dkim-exchange-<version>.cdx.json, generated from the staged module files.

    Fails if a required file is missing or the configuration library and the agent have different versions.

.EXAMPLE
    .\build\package.ps1
    .\build\package.ps1 -OutputPath C:\out
#>
[CmdletBinding()]
param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\dist')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Windows PowerShell 5.1 would otherwise write zip entry names with backslashes
[AppContext]::SetSwitch('Switch.System.IO.Compression.ZipFile.UseBackslash', $false)

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# Files each program cannot run without
$libraries = @(
    'MimeKit.Core.dll', 'MimeKit.Cryptography.dll', 'BouncyCastle.Cryptography.dll',
    'System.Memory.dll', 'System.Buffers.dll', 'System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.dll'
)
$required = [ordered]@{
    'src\Configuration.DkimSigner.Cli\bin\Release' =
        @('DkimSigner.Cli.dll') + $libraries + @('DnsClient.dll')
    'src\Exchange.DkimSigner\bin\Release'      = @('ExchangeDkimSigner.dll') + $libraries
}

foreach ($dir in $required.Keys) {
    $missing = $required[$dir] | Where-Object { -not (Test-Path (Join-Path $root "$dir\$_")) }
    if ($missing) { throw "Missing in ${dir}: $($missing -join ', '). Run build\build.ps1 first." }
}

$versions = 'src\Configuration.DkimSigner.Cli\bin\Release\DkimSigner.Cli.dll',
            'src\Exchange.DkimSigner\bin\Release\ExchangeDkimSigner.dll' |
    ForEach-Object {
        $version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $root $_)).Version
        if ($version.Revision -gt 0) { $version.ToString(4) } else { $version.ToString(3) }
    }
if ($versions[0] -ne $versions[1]) {
    throw "Version mismatch: configuration library $($versions[0]), agent $($versions[1])."
}
$name = "dkim-exchange-$($versions[0])"

New-Item -ItemType Directory -Force $OutputPath | Out-Null
$OutputPath = (Resolve-Path $OutputPath).Path
$fullZip = Join-Path $OutputPath "$name.zip"
if (Test-Path $fullZip) { Remove-Item $fullZip }
$oldConfigZip = Join-Path $OutputPath 'Configuration.DkimSigner.zip'
if (Test-Path $oldConfigZip) { Remove-Item $oldConfigZip }

$stage = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$module = Join-Path $stage 'DkimSigner'
try {
    New-Item -ItemType Directory -Force $module | Out-Null
    foreach ($dir in $required.Keys) {
        foreach ($file in Get-ChildItem (Join-Path $root $dir) -File) {
            $target = Join-Path $module $file.Name
            if (Test-Path $target) {
                $existing = (Get-FileHash $target -Algorithm SHA256).Hash
                $incoming = (Get-FileHash $file.FullName -Algorithm SHA256).Hash
                if ($existing -ne $incoming) {
                    throw "Conflicting file in package: $($file.Name)"
                }
                continue
            }
            Copy-Item $file.FullName $target
        }
    }
    Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'LICENSE') $module
    Copy-Item (Join-Path $root 'src\powershell\DkimSigner.psm1'), (Join-Path $root 'src\powershell\DkimSigner.psd1') $module
    & (Join-Path $PSScriptRoot 'docs.ps1') -Source $root -OutputFile (Join-Path $module "$name.html")
    & (Join-Path $PSScriptRoot 'sbom.ps1') -ModulePath $module -Version $versions[0] -OutputFile (Join-Path $module "$name.cdx.json")
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $fullZip, 'Optimal', $false)
}
finally {
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
}

# Check the zip itself, not just the build output
$archive = [IO.Compression.ZipFile]::OpenRead($fullZip)
try { $entries = @($archive.Entries | ForEach-Object { $_.FullName }) }
finally { $archive.Dispose() }
$expected = foreach ($dir in $required.Keys) {
    foreach ($file in $required[$dir]) { "DkimSigner/$file" }
}
$expected += "DkimSigner/$name.html", "DkimSigner/$name.cdx.json", 'DkimSigner/DkimSigner.psm1', 'DkimSigner/DkimSigner.psd1'
$missing = $expected | Where-Object { $entries -notcontains $_ }
if ($missing) { throw "$fullZip is incomplete, missing: $($missing -join ', ')" }
$nested = $entries | Where-Object { $_ -notlike 'DkimSigner/*' }
if ($nested) { throw "$fullZip has unexpected paths outside the DkimSigner module: $($nested -join ', ')" }
$gui = $entries | Where-Object { $_ -like '*Configuration.DkimSigner*' }
if ($gui) { throw "$fullZip still contains the Windows Forms tool: $($gui -join ', ')" }

$sums = Get-FileHash $fullZip -Algorithm SHA256 |
    ForEach-Object { '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf) }
[IO.File]::WriteAllText((Join-Path $OutputPath 'SHA256SUMS.txt'), ($sums -join "`n") + "`n")

Get-Item $fullZip | ForEach-Object { '{0}  {1:N0} bytes' -f $_.FullName, $_.Length }
