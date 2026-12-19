@{
    RootModule = 'DkimSigner.psm1'
    ModuleVersion = '3.5.4.6'
    GUID = '9c4e2b71-6a18-4f0d-8b55-1d7e3c9a2046'
    Author = 'dkim-exchange'
    CompanyName = 'dkim-exchange'
    Description = 'Install and configure Exchange DKIM Signer from PowerShell.'
    PowerShellVersion = '5.1'
    FunctionsToExport = @(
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
    CmdletsToExport = @()
    VariablesToExport = @()
    AliasesToExport = @()
}
