<#
.SYNOPSIS
    Writes a CycloneDX SBOM for the staged DkimSigner module folder.

.DESCRIPTION
    Reads the files that will go into the release zip and writes a CycloneDX 1.5 JSON file.
    package.ps1 calls this after the module folder is staged.

.EXAMPLE
    .\build\sbom.ps1 -ModulePath C:\stage\DkimSigner -Version 3.5.4.6 -OutputFile C:\stage\DkimSigner\dkim-exchange-3.5.4.6.cdx.json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ModulePath,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$OutputFile
)

$ErrorActionPreference = 'Stop'
$ModulePath = (Resolve-Path -LiteralPath $ModulePath).Path

function Get-Sha256([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Get-ProductVersion([string]$path) {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($path)
    $value = $info.ProductVersion
    if (-not $value) { $value = $info.FileVersion }
    if (-not $value) { return $null }
    $value = ($value -split '\+', 2)[0]
    if ($value -match '^(\d+\.\d+\.\d+)\.0$') { return $Matches[1] }
    return $value
}

function New-License([string]$id) {
    return @{ license = @{ id = $id } }
}

function New-FileComponent {
    param(
        [string]$Path,
        [string]$Name,
        [string]$Type,
        [string]$ComponentVersion,
        [string]$Purl,
        [string]$License,
        [string]$Publisher
    )

    $component = [ordered]@{
        type = $Type
        'bom-ref' = $Purl
        name = $Name
        version = $ComponentVersion
        hashes = @(
            @{ alg = 'SHA-256'; content = (Get-Sha256 $Path) }
        )
    }
    if ($Purl) { $component.purl = $Purl }
    if ($Publisher) { $component.publisher = $Publisher }
    if ($License) { $component.licenses = @(New-License $License) }
    $component.properties = @(
        @{ name = 'dkim-exchange:file'; value = [IO.Path]::GetFileName($Path) }
    )
    return $component
}

$libraries = @{
    'MimeKit.Core.dll' = @{ Name = 'MimeKit.Core'; Package = 'MimeKit'; License = 'MIT'; Publisher = 'Jeffrey Stedfast' }
    'MimeKit.Cryptography.dll' = @{ Name = 'MimeKit.Cryptography'; Package = 'MimeKit'; License = 'MIT'; Publisher = 'Jeffrey Stedfast' }
    'BouncyCastle.Cryptography.dll' = @{ Name = 'BouncyCastle.Cryptography'; Package = 'BouncyCastle.Cryptography'; License = 'MIT'; Publisher = 'Legion of the Bouncy Castle Inc.' }
    'DnsClient.dll' = @{ Name = 'DnsClient'; Package = 'DnsClient'; License = 'Apache-2.0'; Publisher = 'MichaCo' }
    'System.Buffers.dll' = @{ Name = 'System.Buffers'; Package = 'System.Buffers'; License = 'MIT'; Publisher = 'Microsoft' }
    'System.Memory.dll' = @{ Name = 'System.Memory'; Package = 'System.Memory'; License = 'MIT'; Publisher = 'Microsoft' }
    'System.Numerics.Vectors.dll' = @{ Name = 'System.Numerics.Vectors'; Package = 'System.Numerics.Vectors'; License = 'MIT'; Publisher = 'Microsoft' }
    'System.Runtime.CompilerServices.Unsafe.dll' = @{ Name = 'System.Runtime.CompilerServices.Unsafe'; Package = 'System.Runtime.CompilerServices.Unsafe'; License = 'MIT'; Publisher = 'Microsoft' }
}

$components = New-Object System.Collections.Generic.List[object]
$dependsOn = New-Object System.Collections.Generic.List[string]

foreach ($file in Get-ChildItem -LiteralPath $ModulePath -File | Sort-Object Name) {
    $library = $libraries[$file.Name]
    if ($library) {
        $componentVersion = Get-ProductVersion $file.FullName
        if (-not $componentVersion) { throw "No version in $($file.Name)." }
        $purl = 'pkg:nuget/{0}@{1}' -f $library.Package, $componentVersion
        $component = New-FileComponent -Path $file.FullName -Name $library.Name -Type 'library' -ComponentVersion $componentVersion -Purl $purl -License $library.License -Publisher $library.Publisher
        $component['bom-ref'] = $purl + '#' + $file.Name
        $components.Add($component)
        $dependsOn.Add($component['bom-ref'])
        continue
    }

    if ($file.Name -in @('ExchangeDkimSigner.dll', 'DkimSigner.Cli.dll')) {
        $componentVersion = Get-ProductVersion $file.FullName
        if ($componentVersion -ne $Version) {
            throw "$($file.Name) is $componentVersion, expected $Version."
        }
        $purl = 'pkg:github/ehlo-pl/dkim-exchange-transportagent@{0}?file_name={1}' -f $Version, $file.Name
        $components.Add((New-FileComponent -Path $file.FullName -Name ([IO.Path]::GetFileNameWithoutExtension($file.Name)) -Type 'library' -ComponentVersion $Version -Purl $purl -License 'LGPL-3.0-or-later' -Publisher 'dkim-exchange'))
        $dependsOn.Add($purl)
        continue
    }

    if ($file.Name -in @('DkimSigner.psd1', 'DkimSigner.psm1')) {
        $purl = 'pkg:github/ehlo-pl/dkim-exchange-transportagent@{0}?file_name={1}' -f $Version, $file.Name
        $components.Add((New-FileComponent -Path $file.FullName -Name $file.Name -Type 'file' -ComponentVersion $Version -Purl $purl -License 'LGPL-3.0-or-later' -Publisher 'dkim-exchange'))
        $dependsOn.Add($purl)
    }
}

$runtime = @(
    @{
        type = 'platform'
        'bom-ref' = 'pkg:generic/dotnet-framework@4.8'
        name = '.NET Framework'
        version = '4.8'
        purl = 'pkg:generic/dotnet-framework@4.8'
        description = 'Required runtime. Not shipped in the package.'
    },
    @{
        type = 'platform'
        'bom-ref' = 'pkg:generic/exchange-server-se'
        name = 'Exchange Server Subscription Edition'
        description = 'Required host. Not shipped in the package.'
    },
    @{
        type = 'platform'
        'bom-ref' = 'pkg:generic/windows-powershell@5.1'
        name = 'Windows PowerShell'
        version = '5.1'
        purl = 'pkg:generic/windows-powershell@5.1'
        description = 'Required to run the DkimSigner module. Not shipped in the package.'
    }
)
foreach ($item in $runtime) {
    $components.Add($item)
    $dependsOn.Add($item.'bom-ref')
}

$productRef = 'pkg:github/ehlo-pl/dkim-exchange-transportagent@' + $Version
$bom = [ordered]@{
    bomFormat = 'CycloneDX'
    specVersion = '1.5'
    serialNumber = 'urn:uuid:' + [guid]::NewGuid().ToString()
    version = 1
    metadata = [ordered]@{
        timestamp = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        tools = @(
            @{
                vendor = 'dkim-exchange'
                name = 'build/sbom.ps1'
                version = $Version
            }
        )
        component = [ordered]@{
            type = 'application'
            'bom-ref' = $productRef
            name = 'dkim-exchange'
            version = $Version
            description = 'Exchange DKIM Signer PowerShell module, transport agent, and configuration library.'
            licenses = @(New-License 'LGPL-3.0-or-later')
            purl = $productRef
            externalReferences = @(
                @{ type = 'vcs'; url = 'https://github.com/ehlo-pl/dkim-exchange-transportagent' }
                @{ type = 'website'; url = 'https://github.com/ehlo-pl/dkim-exchange-transportagent' }
                @{ type = 'license'; url = 'https://github.com/ehlo-pl/dkim-exchange-transportagent/blob/master/LICENSE' }
            )
        }
    }
    components = $components
    dependencies = @(
        @{
            ref = $productRef
            dependsOn = @($dependsOn | Select-Object -Unique)
        }
    )
}

$json = $bom | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText($OutputFile, $json + "`n")
