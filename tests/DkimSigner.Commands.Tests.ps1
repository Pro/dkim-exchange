# Pester 5 tests for the exported DkimSigner PowerShell commands.
# build.ps1 stages the module from src\powershell\ and the matching CLI build output.

BeforeAll {
    $configuration = $env:DKIM_TEST_CONFIGURATION
    if (-not $configuration) { $configuration = 'Debug' }

    $repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
    $cliBin = Join-Path $repoRoot "src\Configuration.DkimSigner.Cli\bin\$configuration"
    if (-not (Test-Path -LiteralPath (Join-Path $cliBin 'DkimSigner.Cli.dll'))) {
        throw "DkimSigner.Cli.dll was not found in $cliBin. Build $configuration first."
    }

    $script:StageRoot = Join-Path $env:TEMP ('dkim-pester-' + [guid]::NewGuid().ToString('N'))
    $script:ModuleRoot = Join-Path $script:StageRoot 'DkimSigner'
    New-Item -ItemType Directory -Force -Path $script:ModuleRoot | Out-Null
    Copy-Item (Join-Path $repoRoot 'src\powershell\DkimSigner.psm1'), (Join-Path $repoRoot 'src\powershell\DkimSigner.psd1') $script:ModuleRoot
    Copy-Item (Join-Path $cliBin '*.dll') $script:ModuleRoot

    Import-Module (Join-Path $script:ModuleRoot 'DkimSigner.psd1') -Force

    function script:Grant-DkimSignerTestKeyAccess {
        param([string]$KeysPath)

        New-Item -ItemType Directory -Force -Path $KeysPath | Out-Null
        $acl = Get-Acl -LiteralPath $KeysPath
        $rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
            [System.Security.Principal.WindowsIdentity]::GetCurrent().User,
            'FullControl',
            'ContainerInherit,ObjectInherit',
            'None',
            'Allow')
        $acl.AddAccessRule($rule)
        Set-Acl -LiteralPath $KeysPath -AclObject $acl
    }

    function script:Get-DkimSignerTestSamAccountName {
        $name = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
        $slash = $name.LastIndexOf('\')
        if ($slash -ge 0 -and $slash -lt ($name.Length - 1)) {
            return $name.Substring($slash + 1)
        }
        return $name
    }

    function script:Get-DkimSignerNormalizedPath {
        param([string]$Path)

        if ([string]::IsNullOrWhiteSpace($Path)) { return $Path }
        return [System.IO.Path]::GetFullPath($Path)
    }
}

AfterAll {
    Remove-Module DkimSigner -ErrorAction SilentlyContinue
    if ($script:StageRoot -and (Test-Path -LiteralPath $script:StageRoot)) {
        Remove-Item -LiteralPath $script:StageRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Describe 'DkimSigner PowerShell commands' {
    BeforeEach {
        $script:Root = Join-Path $script:StageRoot ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force -Path $script:Root | Out-Null
    }

    AfterEach {
        if ($script:Root -and (Test-Path -LiteralPath $script:Root)) {
            Remove-Item -LiteralPath $script:Root -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

Describe 'DkimSigner module' {
    It 'exports the documented commands' {
        $exported = @(Get-Command -Module DkimSigner | Select-Object -ExpandProperty Name | Sort-Object)
        $exported | Should -Be @(
            'Export-DkimSignerConfig',
            'Get-DkimSignerConfig',
            'Get-DkimSignerDomain',
            'Import-DkimSignerConfig',
            'Install-DkimSigner',
            'New-DkimSignerKey',
            'Remove-DkimSignerDomain',
            'Set-DkimSignerConfig',
            'Set-DkimSignerDomain',
            'Test-DkimSignerDns',
            'Uninstall-DkimSigner'
        )
    }

    It 'accepts -WhatIf on every exported command' {
        foreach ($command in Get-Command -Module DkimSigner) {
            $command.Parameters.ContainsKey('WhatIf') | Should -BeTrue -Because "$($command.Name) should support -WhatIf"
        }
    }
}

Describe 'Get-DkimSignerConfig and Set-DkimSignerConfig' {
    It 'writes settings that Get-DkimSignerConfig reads back' {
        $saved = Set-DkimSignerConfig -Root $script:Root -LogLevel 2 -Algorithm RsaSha256 -HeaderCanonicalization Relaxed -BodyCanonicalization Relaxed -RequireInternalSender $true -HeadersToSign From, Subject
        $saved.Loglevel | Should -Be '2'
        $saved.RequireInternalSender | Should -Be 'True'

        $config = Get-DkimSignerConfig -Root $script:Root
        $config.Loglevel | Should -Be '2'
        $config.SigningAlgorithm | Should -Be 'RsaSha256'
        $config.HeaderCanonicalization | Should -Be 'Relaxed'
        $config.BodyCanonicalization | Should -Be 'Relaxed'
        $config.RequireInternalSender | Should -Be 'True'
        $config.HeadersToSign | Should -Be 'From,Subject'
    }

    It 'leaves settings unchanged when Set-DkimSignerConfig uses -WhatIf' {
        Set-DkimSignerConfig -Root $script:Root -LogLevel 2 | Out-Null
        Set-DkimSignerConfig -Root $script:Root -LogLevel 4 -WhatIf
        (Get-DkimSignerConfig -Root $script:Root -WhatIf).Loglevel | Should -Be '2'
    }
}

Describe 'New-DkimSignerKey' {
    It 'creates a key and returns the suggested DNS record' {
        $key = New-DkimSignerKey -Root $script:Root -Path 'example.com.pem' -Bits 1024
        $key.Path | Should -Be (Join-Path $script:Root 'keys\example.com.pem')
        $key.DnsRecord | Should -Match 'v=DKIM1; k=rsa; p='
        Test-Path -LiteralPath $key.Path | Should -BeTrue
        Test-Path -LiteralPath ($key.Path + '.pub') | Should -BeTrue
    }

    It 'does not create a key when -WhatIf is used' {
        New-DkimSignerKey -Root $script:Root -Path 'whatif.pem' -Bits 1024 -WhatIf
        Test-Path -LiteralPath (Join-Path $script:Root 'keys\whatif.pem') | Should -BeFalse
    }

    It 'rejects an unsupported key size' {
        { New-DkimSignerKey -Root $script:Root -Path 'bad.pem' -Bits 512 } | Should -Throw
    }
}

Describe 'Get-DkimSignerDomain, Set-DkimSignerDomain, and Remove-DkimSignerDomain' {
    BeforeEach {
        Set-DkimSignerConfig -Root $script:Root -LogLevel 2 | Out-Null
        New-DkimSignerKey -Root $script:Root -Path 'example.com.pem' -Bits 1024 | Out-Null
    }

    It 'adds, lists, and removes a domain' {
        $saved = Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector selector1 -PrivateKeyFile example.com.pem
        $saved.Domain | Should -Be 'example.com'
        $saved.Selector | Should -Be 'selector1'
        $saved.PrivateKeyFile | Should -Be 'example.com.pem'

        $listed = @(Get-DkimSignerDomain -Root $script:Root)
        $listed.Count | Should -Be 1
        $listed[0].Domain | Should -Be 'example.com'

        Remove-DkimSignerDomain -Root $script:Root -Domain example.com -Confirm:$false
        @(Get-DkimSignerDomain -Root $script:Root).Count | Should -Be 0
    }

    It 'rejects an invalid selector' {
        { Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector '-bad' -PrivateKeyFile example.com.pem } | Should -Throw
        @(Get-DkimSignerDomain -Root $script:Root).Count | Should -Be 0
    }

    It 'leaves domains unchanged when set or remove uses -WhatIf' {
        Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector selector1 -PrivateKeyFile example.com.pem | Out-Null
        Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector selector2 -PrivateKeyFile example.com.pem -WhatIf
        Remove-DkimSignerDomain -Root $script:Root -Domain example.com -WhatIf

        $listed = @(Get-DkimSignerDomain -Root $script:Root -WhatIf)
        $listed.Count | Should -Be 1
        $listed[0].Selector | Should -Be 'selector1'
    }
}

Describe 'Export-DkimSignerConfig and Import-DkimSignerConfig' {
    BeforeEach {
        Set-DkimSignerConfig -Root $script:Root -LogLevel 2 -Algorithm RsaSha256 | Out-Null
        New-DkimSignerKey -Root $script:Root -Path 'example.com.pem' -Bits 1024 | Out-Null
        Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector selector1 -PrivateKeyFile example.com.pem | Out-Null
    }

    It 'roundtrips settings and keys' {
        $zip = Join-Path $script:Root 'export.zip'
        $exported = Export-DkimSignerConfig -Root $script:Root -Path $zip
        Get-DkimSignerNormalizedPath $exported.FullName | Should -Be (Get-DkimSignerNormalizedPath $zip)
        Test-Path -LiteralPath $zip | Should -BeTrue

        $imported = Join-Path $script:Root 'imported'
        Grant-DkimSignerTestKeyAccess (Join-Path $imported 'keys')
        $config = Import-DkimSignerConfig -Root $imported -Path $zip -LogLevel 4
        $config.Loglevel | Should -Be '4'
        Test-Path -LiteralPath (Join-Path $imported 'settings.xml') | Should -BeTrue
        Test-Path -LiteralPath (Join-Path $imported 'keys\example.com.pem') | Should -BeTrue

        $domain = @(Get-DkimSignerDomain -Root $imported)
        $domain[0].Domain | Should -Be 'example.com'
        $domain[0].Selector | Should -Be 'selector1'
    }

    It 'writes the default zip name in the current directory' {
        $work = Join-Path $script:Root 'cwd'
        New-Item -ItemType Directory -Force -Path $work | Out-Null
        $previous = [Environment]::CurrentDirectory
        [Environment]::CurrentDirectory = $work
        Set-Location -LiteralPath $work
        try {
            $exported = Export-DkimSignerConfig -Root $script:Root
            $sam = Get-DkimSignerTestSamAccountName
            $exported.Name | Should -Match ('^dkim-config-\d{8}-\d{6}Z-' + [regex]::Escape($env:COMPUTERNAME) + '-' + [regex]::Escape($sam) + '\.zip$')
            Get-DkimSignerNormalizedPath $exported.DirectoryName | Should -Be (Get-DkimSignerNormalizedPath $work)
        }
        finally {
            [Environment]::CurrentDirectory = $previous
            Set-Location -LiteralPath $previous
        }
    }

    It 'does not write or import when -WhatIf is used' {
        $zip = Join-Path $script:Root 'export.zip'
        Export-DkimSignerConfig -Root $script:Root -Path $zip -WhatIf
        Test-Path -LiteralPath $zip | Should -BeFalse

        Export-DkimSignerConfig -Root $script:Root -Path $zip | Out-Null
        $imported = Join-Path $script:Root 'imported-whatif'
        Import-DkimSignerConfig -Root $imported -Path $zip -WhatIf
        Test-Path -LiteralPath (Join-Path $imported 'settings.xml') | Should -BeFalse
    }
}

Describe 'Test-DkimSignerDns' {
    It 'returns a result object when the DNS record does not match' {
        Set-DkimSignerConfig -Root $script:Root -LogLevel 2 | Out-Null
        New-DkimSignerKey -Root $script:Root -Path 'example.com.pem' -Bits 1024 | Out-Null
        Set-DkimSignerDomain -Root $script:Root -Domain example.com -Selector selector1 -PrivateKeyFile example.com.pem | Out-Null

        $result = Test-DkimSignerDns -Root $script:Root -Domain example.com -Selector selector1 -Server '127.0.0.1'
        $result.Domain | Should -Be 'example.com'
        $result.Selector | Should -Be 'selector1'
        $result.KeyMatches | Should -BeFalse
        $result.Record | Should -Not -BeNullOrEmpty
    }
}

Describe 'Install-DkimSigner and Uninstall-DkimSigner' {
    It 'does not install when -WhatIf is used' {
        $installRoot = Join-Path $script:Root 'install'
        Install-DkimSigner -Root $installRoot -WhatIf
        Test-Path -LiteralPath $installRoot | Should -BeFalse
    }

    It 'does not uninstall when -WhatIf is used' {
        Set-DkimSignerConfig -Root $script:Root -LogLevel 2 | Out-Null
        Uninstall-DkimSigner -Root $script:Root -RemoveFiles -WhatIf
        Test-Path -LiteralPath (Join-Path $script:Root 'settings.xml') | Should -BeTrue
    }

    It 'fails install before copying files when Exchange transport is unavailable' {
        if (Get-Service -Name MSExchangeTransport -ErrorAction SilentlyContinue) {
            Set-ItResult -Skipped -Because 'Exchange transport is installed on this machine'
            return
        }

        $installRoot = Join-Path $script:Root 'install-fail'
        { Install-DkimSigner -Root $installRoot } | Should -Throw
        Test-Path -LiteralPath $installRoot | Should -BeFalse
    }
}
}
