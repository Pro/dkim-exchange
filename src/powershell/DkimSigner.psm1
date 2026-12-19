# Thin PowerShell layer over DkimSigner.Cli.dll.
# Exchange and Windows operations stay in this module. Package, settings, keys, and DNS checks go to the library.

$script:ModuleRoot = $PSScriptRoot
$script:CliLoaded = $false

function Import-DkimSignerCli {
    if ($script:CliLoaded) { return }

    $dll = Join-Path $script:ModuleRoot 'DkimSigner.Cli.dll'
    if (-not (Test-Path -LiteralPath $dll)) {
        throw "DkimSigner.Cli.dll was not found next to the module: $dll"
    }

    if (-not ('DkimSignerCliLoader' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection;
public static class DkimSignerCliLoader {
    public static string Directory;
    public static Assembly Resolve(object sender, ResolveEventArgs args) {
        string path = Path.Combine(Directory, new AssemblyName(args.Name).Name + ".dll");
        if (File.Exists(path)) return Assembly.LoadFrom(path);
        return null;
    }
}
"@
    }

    [DkimSignerCliLoader]::Directory = $script:ModuleRoot
    $resolve = [DkimSignerCliLoader].GetMethod('Resolve')
    $handler = [Delegate]::CreateDelegate([ResolveEventHandler], $resolve)
    [AppDomain]::CurrentDomain.add_AssemblyResolve($handler)
    [void][Reflection.Assembly]::LoadFrom($dll)
    $script:CliLoaded = $true
}

function Invoke-DkimSignerCliCore {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$ArgumentList
    )

    Import-DkimSignerCli
    $output = New-Object System.IO.StringWriter
    $errorText = New-Object System.IO.StringWriter
    $code = [Configuration.DkimSigner.Cli.CliApp]::Run([string[]]$ArgumentList, $output, $errorText)
    $lines = @()
    $text = $output.ToString().TrimEnd()
    if ($text.Length -gt 0) {
        $lines = @($text -split '\r?\n')
    }
    $errors = $errorText.ToString().TrimEnd()
    return [pscustomobject]@{
        Code = $code
        Lines = $lines
        Error = $errors
    }
}

function Invoke-DkimSignerCli {
    param(
        [Parameter(Mandatory = $true)]
        [string[]]$ArgumentList
    )

    $result = Invoke-DkimSignerCliCore $ArgumentList
    if ($result.Code -ne 0) {
        $message = $result.Error
        if (-not $message) { $message = ($result.Lines -join [Environment]::NewLine) }
        throw $message
    }
    return $result.Lines
}

function Get-DkimSignerRoot {
    param([string]$Root)
    Import-DkimSignerCli
    if ($Root) { return $Root }
    return [Configuration.DkimSigner.Constants]::DkimSignerPath
}

function ConvertFrom-DkimSignerLines {
    param([string[]]$Lines)
    $result = [ordered]@{}
    foreach ($line in $Lines) {
        $parts = $line -split '=', 2
        if ($parts.Count -eq 2) {
            $result[$parts[0]] = $parts[1]
        }
    }
    return [pscustomobject]$result
}

function Get-DkimSignerConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([string]$Root)

    $rootPath = Get-DkimSignerRoot $Root
    ConvertFrom-DkimSignerLines (Invoke-DkimSignerCli @('config', 'show', '--root', $rootPath))
}

function Set-DkimSignerConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [string]$Root,
        [ValidateRange(0, 4)]
        [int]$LogLevel,
        [ValidateSet('RsaSha1', 'RsaSha256')]
        [string]$Algorithm,
        [ValidateSet('Simple', 'Relaxed')]
        [string]$HeaderCanonicalization,
        [ValidateSet('Simple', 'Relaxed')]
        [string]$BodyCanonicalization,
        [bool]$RequireInternalSender,
        [string[]]$HeadersToSign
    )

    $rootPath = Get-DkimSignerRoot $Root
    if (-not $PSCmdlet.ShouldProcess((Join-Path $rootPath ([Configuration.DkimSigner.Constants]::DkimSignerSettingsFile)), 'Set DKIM Signer configuration')) { return }
    $arguments = @('config', 'set', '--root', $rootPath)
    if ($PSBoundParameters.ContainsKey('LogLevel')) { $arguments += @('--log-level', "$LogLevel") }
    if ($Algorithm) { $arguments += @('--algorithm', $Algorithm) }
    if ($HeaderCanonicalization) { $arguments += @('--header-canonicalization', $HeaderCanonicalization) }
    if ($BodyCanonicalization) { $arguments += @('--body-canonicalization', $BodyCanonicalization) }
    if ($PSBoundParameters.ContainsKey('RequireInternalSender')) { $arguments += @('--require-internal-sender', $RequireInternalSender.ToString().ToLowerInvariant()) }
    if ($HeadersToSign) { $arguments += @('--headers', ($HeadersToSign -join ',')) }
    ConvertFrom-DkimSignerLines (Invoke-DkimSignerCli $arguments)
}

function Export-DkimSignerConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [string]$Path,
        [string]$Root
    )

    $rootPath = Get-DkimSignerRoot $Root
    $target = if ($Path) { $Path } else { (Get-Location).Path }
    if (-not $PSCmdlet.ShouldProcess($target, 'Export DKIM Signer configuration')) { return }
    $arguments = @('config', 'export', '--root', $rootPath)
    if ($Path) { $arguments += @('--out', $Path) }
    $zip = (Invoke-DkimSignerCli $arguments | Select-Object -Last 1).Trim()
    Get-Item -LiteralPath $zip
}

function Import-DkimSignerConfig {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,
        [string]$Root,
        [ValidateRange(0, 4)]
        [int]$LogLevel
    )

    $rootPath = Get-DkimSignerRoot $Root
    $zip = (Resolve-Path -LiteralPath $Path).Path
    if (-not $PSCmdlet.ShouldProcess($rootPath, "Import DKIM Signer configuration from $zip")) { return }
    $arguments = @('config', 'import', '--root', $rootPath, '--zip', $zip)
    if ($PSBoundParameters.ContainsKey('LogLevel')) { $arguments += @('--log-level', "$LogLevel") }
    ConvertFrom-DkimSignerLines (Invoke-DkimSignerCli $arguments)
}

function Get-DkimSignerDomain {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param([string]$Root)

    $rootPath = Get-DkimSignerRoot $Root
    foreach ($line in (Invoke-DkimSignerCli @('domain', 'list', '--root', $rootPath))) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $parts = $line -split "`t", 3
        [pscustomobject]@{
            Domain = $parts[0]
            Selector = $parts[1]
            PrivateKeyFile = $parts[2]
        }
    }
}

function Set-DkimSignerDomain {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Domain,
        [Parameter(Mandatory = $true)]
        [string]$Selector,
        [Parameter(Mandatory = $true)]
        [string]$PrivateKeyFile,
        [string]$Root
    )

    $rootPath = Get-DkimSignerRoot $Root
    if (-not $PSCmdlet.ShouldProcess($Domain, 'Set DKIM Signer domain')) { return }
    Invoke-DkimSignerCli @('domain', 'set', '--root', $rootPath, '--domain', $Domain, '--selector', $Selector, '--key', $PrivateKeyFile) | Out-Null
    Get-DkimSignerDomain -Root $rootPath | Where-Object { $_.Domain -eq $Domain }
}

function Remove-DkimSignerDomain {
    [CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Domain,
        [string]$Root
    )

    $rootPath = Get-DkimSignerRoot $Root
    if (-not $PSCmdlet.ShouldProcess($Domain, 'Remove DKIM Signer domain')) { return }
    Invoke-DkimSignerCli @('domain', 'remove', '--root', $rootPath, '--domain', $Domain)
}

function New-DkimSignerKey {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,
        [ValidateSet(1024, 2048, 4096)]
        [int]$Bits = 2048,
        [string]$Root
    )

    $rootPath = Get-DkimSignerRoot $Root
    if (-not $PSCmdlet.ShouldProcess($Path, 'Create DKIM Signer key')) { return }
    $lines = Invoke-DkimSignerCli @('key', 'generate', '--root', $rootPath, '--out', $Path, '--bits', "$Bits")
    [pscustomobject]@{
        Path = $lines[0]
        DnsRecord = $lines[1]
    }
}

function Test-DkimSignerDns {
    [CmdletBinding(SupportsShouldProcess = $true)]
    param(
        [Parameter(Mandatory = $true)]
        [string]$Domain,
        [Parameter(Mandatory = $true)]
        [string]$Selector,
        [string]$PrivateKeyFile,
        [string]$Root,
        [switch]$ExchangeDns,
        [string[]]$Server
    )

    $rootPath = Get-DkimSignerRoot $Root
    $arguments = @('dns', 'check', '--root', $rootPath, '--domain', $Domain, '--selector', $Selector)
    if ($PrivateKeyFile) { $arguments += @('--key', $PrivateKeyFile) }

    $servers = @($Server)
    if ($ExchangeDns -and $servers.Count -eq 0) {
        $servers = @(Get-DkimSignerExchangeDnsServer)
    }
    foreach ($address in $servers) {
        $arguments += @('--server', $address)
    }

    $result = Invoke-DkimSignerCliCore $arguments
    $output = @($result.Lines)
    if ($result.Code -ne 0 -and $result.Error) {
        $output += $result.Error
    }
    [pscustomobject]@{
        Domain = $Domain
        Selector = $Selector
        Record = if ($output.Count -gt 0) { "$($output[0])" } else { '' }
        Status = if ($output.Count -gt 1) { "$($output[1])" } else { '' }
        KeyMatches = ($result.Code -eq 0)
    }
}

function Get-DkimSignerExchangeDnsServer {
    $service = $null
    try {
        $service = Get-TransportService -Identity $env:COMPUTERNAME -ErrorAction Stop
    }
    catch {
        $service = Get-TransportService -ErrorAction Stop
    }

    $external = @($service.ExternalDNSServers | ForEach-Object { "$_" } | Where-Object { $_ })
    if ($external.Count -gt 0) { return $external }
    return @($service.InternalDNSServers | ForEach-Object { "$_" } | Where-Object { $_ })
}

function Get-DkimSignerModuleSource {
    param([string]$Path)

    if (-not $Path) {
        return [pscustomobject]@{ Path = $script:ModuleRoot; Extracted = $null }
    }

    $resolved = (Resolve-Path -LiteralPath $Path).Path
    if (Test-Path -LiteralPath $resolved -PathType Container) {
        if (Test-Path -LiteralPath (Join-Path $resolved 'DkimSigner.psd1')) {
            return [pscustomobject]@{ Path = $resolved; Extracted = $null }
        }
        $nested = Join-Path $resolved 'DkimSigner'
        if (Test-Path -LiteralPath (Join-Path $nested 'DkimSigner.psd1')) {
            return [pscustomobject]@{ Path = $nested; Extracted = $null }
        }
        throw "No DkimSigner module was found in $resolved"
    }

    Invoke-DkimSignerCli @('package', 'verify', '--zip', $resolved) | Out-Null
    $extract = (Invoke-DkimSignerCli @('package', 'extract', '--zip', $resolved) | Select-Object -Last 1).Trim()
    return [pscustomobject]@{ Path = $extract; Extracted = $extract }
}

function Copy-DkimSignerModule {
    param(
        [string]$Source,
        [string]$Destination
    )

    $windowsForms = @(
        'Configuration.DkimSigner.exe',
        'Configuration.DkimSigner.exe.config',
        'Configuration.DkimSigner.pdb'
    )
    $sameFolder = [IO.Path]::GetFullPath($Source).TrimEnd('\') -eq [IO.Path]::GetFullPath($Destination).TrimEnd('\')

    if (-not $sameFolder) {
        New-Item -ItemType Directory -Force -Path $Destination | Out-Null
        $skip = @('README.md', 'LICENSE') + $windowsForms
        Get-ChildItem -LiteralPath $Source -File | Where-Object {
            $_.Name -notin $skip
        } | Copy-Item -Destination $Destination -Force
    }

    foreach ($name in $windowsForms) {
        $leftover = Join-Path $Destination $name
        if (Test-Path -LiteralPath $leftover) {
            Remove-Item -LiteralPath $leftover -Force
        }
    }
}

function Install-DkimSigner {
    [CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
    param(
        [string]$Path,
        [string]$Root
    )

    $rootPath = Get-DkimSignerRoot $Root
    $target = if ($Path) { "$rootPath from $Path" } else { $rootPath }
    if (-not $PSCmdlet.ShouldProcess($target, 'Install Exchange DKIM Signer')) { return }

    $source = Get-DkimSignerModuleSource $Path
    $extract = $source.Extracted

    $service = Get-Service -Name MSExchangeTransport -ErrorAction Stop
    $stoppedHere = $false
    try {
        if ($service.Status -ne 'Stopped') {
            Stop-Service -Name MSExchangeTransport -ErrorAction Stop
            $stoppedHere = $true
        }

        Copy-DkimSignerModule -Source $source.Path -Destination $rootPath
        Invoke-DkimSignerCli @('package', 'cleanup', '--program', $rootPath, '--package', $source.Path) | Out-Null
        Invoke-DkimSignerCli @('keys', 'protect', '--root', $rootPath) | Out-Null

        $eventLogSource = [Configuration.DkimSigner.Constants]::DkimSignerEventlogSource
        if (-not [System.Diagnostics.EventLog]::SourceExists($eventLogSource)) {
            New-EventLog -LogName Application -Source $eventLogSource
        }

        $agentName = [Configuration.DkimSigner.Constants]::DkimSignerAgentName
        $agent = Get-TransportAgent | Where-Object { $_.Identity -eq $agentName }
        if (-not $agent) {
            $dll = Join-Path $rootPath ([Configuration.DkimSigner.Constants]::DkimSignerAgentDll)
            Install-TransportAgent -Name $agentName -TransportAgentFactory 'Exchange.DkimSigner.DkimSigningRoutingAgentFactory' -AssemblyPath $dll -Confirm:$false
        }
        Enable-TransportAgent -Identity $agentName -Confirm:$false

        $version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $rootPath 'DkimSigner.Cli.dll')).ProductVersion
        $uninstall = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$agentName"
        New-Item -Path $uninstall -Force | Out-Null
        New-ItemProperty -Path $uninstall -Name DisplayName -Value "$agentName $version" -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstall -Name DisplayVersion -Value $version -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstall -Name Publisher -Value 'dkim-exchange' -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstall -Name InstallLocation -Value $rootPath -PropertyType String -Force | Out-Null
        $manifest = Join-Path $rootPath 'DkimSigner.psd1'
        $versionFolder = Join-Path $env:ProgramFiles "WindowsPowerShell\Modules\DkimSigner\$version"
        Copy-DkimSignerModule -Source $rootPath -Destination $versionFolder
        $uninstallCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"Import-Module '$manifest'; Uninstall-DkimSigner -RemoveFiles`""
        New-ItemProperty -Path $uninstall -Name UninstallString -Value $uninstallCommand -PropertyType String -Force | Out-Null
    }
    finally {
        if ($stoppedHere -or (Get-Service -Name MSExchangeTransport).Status -ne 'Running') {
            Start-Service -Name MSExchangeTransport -ErrorAction SilentlyContinue
        }
        if ($extract) {
            try { Invoke-DkimSignerCli @('package', 'discard', '--path', $extract) | Out-Null } catch { }
        }
    }
}

function Uninstall-DkimSigner {
    [CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'High')]
    param(
        [string]$Root,
        [switch]$RemoveFiles
    )

    $rootPath = Get-DkimSignerRoot $Root
    $action = if ($RemoveFiles) { 'Uninstall Exchange DKIM Signer and remove files' } else { 'Uninstall Exchange DKIM Signer' }
    if (-not $PSCmdlet.ShouldProcess($rootPath, $action)) { return }

    $agentName = [Configuration.DkimSigner.Constants]::DkimSignerAgentName
    $agent = Get-TransportAgent | Where-Object { $_.Identity -eq $agentName }
    if ($agent) {
        Disable-TransportAgent -Identity $agentName -Confirm:$false
        Uninstall-TransportAgent -Identity $agentName -Confirm:$false
    }

    Restart-Service -Name MSExchangeTransport -ErrorAction Stop

    $uninstall = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$agentName"
    if (Test-Path -LiteralPath $uninstall) {
        Remove-Item -LiteralPath $uninstall -Recurse -Force
    }

    $modules = Join-Path $env:ProgramFiles 'WindowsPowerShell\Modules\DkimSigner'
    if ($RemoveFiles -and (Test-Path -LiteralPath $modules)) {
        Remove-Item -LiteralPath $modules -Recurse -Force
    }

    if ($RemoveFiles -and (Test-Path -LiteralPath $rootPath)) {
        Remove-Item -LiteralPath $rootPath -Recurse -Force
    }
}

Export-ModuleMember -Function @(
    'Get-DkimSignerConfig',
    'Set-DkimSignerConfig',
    'Export-DkimSignerConfig',
    'Import-DkimSignerConfig',
    'Get-DkimSignerDomain',
    'Set-DkimSignerDomain',
    'Remove-DkimSignerDomain',
    'New-DkimSignerKey',
    'Test-DkimSignerDns',
    'Install-DkimSigner',
    'Uninstall-DkimSigner'
)
