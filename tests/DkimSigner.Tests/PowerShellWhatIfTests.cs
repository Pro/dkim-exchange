using System;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DkimSigner.Tests
{
	[TestClass]
	public class PowerShellWhatIfTests
	{
		private string work;
		private string module;
		private string root;

		[TestInitialize]
		public void CreateLayout()
		{
			work = Path.Combine(Path.GetTempPath(), "dkim-whatif-" + Guid.NewGuid().ToString("N"));
			module = Path.Combine(work, "DkimSigner");
			root = Path.Combine(work, "root");
			Directory.CreateDirectory(module);
			Directory.CreateDirectory(root);

			string repo = FindRepositoryRoot();
			File.Copy(Path.Combine(repo, "src", "powershell", "DkimSigner.psm1"), Path.Combine(module, "DkimSigner.psm1"));
			File.Copy(Path.Combine(repo, "src", "powershell", "DkimSigner.psd1"), Path.Combine(module, "DkimSigner.psd1"));

			string output = AppDomain.CurrentDomain.BaseDirectory;
			foreach (string dll in Directory.GetFiles(output, "*.dll"))
			{
				File.Copy(dll, Path.Combine(module, Path.GetFileName(dll)), true);
			}
		}

		[TestCleanup]
		public void DeleteLayout()
		{
			if (work != null && Directory.Exists(work))
			{
				Directory.Delete(work, true);
			}
		}

		[TestMethod]
		[DoNotParallelize]
		public void Commands_AcceptWhatIf_AndMutatingCommandsLeaveStateUnchanged()
		{
			string script = Path.Combine(work, "whatif.ps1");
			File.WriteAllText(script, @"
$ErrorActionPreference = 'Stop'
Import-Module '" + Escape(Path.Combine(module, "DkimSigner.psd1")) + @"' -Force

$commands = @(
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
foreach ($name in $commands) {
    if (-not (Get-Command $name).Parameters.ContainsKey('WhatIf')) {
        throw ""$name does not accept -WhatIf""
    }
}

$root = '" + Escape(root) + @"'
Set-DkimSignerConfig -Root $root -LogLevel 2
Set-DkimSignerConfig -Root $root -LogLevel 4 -WhatIf
$config = Get-DkimSignerConfig -Root $root -WhatIf
if ($config.Loglevel -ne '2') { throw 'Set-DkimSignerConfig -WhatIf changed settings.xml' }

New-DkimSignerKey -Root $root -Path 'whatif.pem' -Bits 1024 -WhatIf
if (Test-Path -LiteralPath (Join-Path $root 'keys\whatif.pem')) { throw 'New-DkimSignerKey -WhatIf created a key' }

$zip = Join-Path $root 'export.zip'
Export-DkimSignerConfig -Root $root -Path $zip -WhatIf
if (Test-Path -LiteralPath $zip) { throw 'Export-DkimSignerConfig -WhatIf wrote a zip' }

Install-DkimSigner -Root (Join-Path $root 'install') -WhatIf
if (Test-Path -LiteralPath (Join-Path $root 'install')) { throw 'Install-DkimSigner -WhatIf created the program folder' }

Uninstall-DkimSigner -Root $root -RemoveFiles -WhatIf
if (-not (Test-Path -LiteralPath (Join-Path $root 'settings.xml'))) { throw 'Uninstall-DkimSigner -WhatIf removed settings.xml' }
");

			ProcessStartInfo start = new ProcessStartInfo
			{
				FileName = "powershell.exe",
				Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"",
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false
			};

			using (Process process = Process.Start(start))
			{
				string output = process.StandardOutput.ReadToEnd();
				string error = process.StandardError.ReadToEnd();
				process.WaitForExit();
				Assert.AreEqual(0, process.ExitCode, output + error);
			}
		}

		private static string FindRepositoryRoot()
		{
			string directory = AppDomain.CurrentDomain.BaseDirectory;
			while (!string.IsNullOrEmpty(directory))
			{
				if (File.Exists(Path.Combine(directory, "DkimSigner.sln")))
				{
					return directory;
				}

				DirectoryInfo parent = Directory.GetParent(directory);
				directory = parent == null ? null : parent.FullName;
			}

			throw new DirectoryNotFoundException("Could not find DkimSigner.sln above the test output.");
		}

		private static string Escape(string value)
		{
			return value.Replace("'", "''");
		}
	}
}
