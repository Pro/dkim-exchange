extern alias dkimcli;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using dkimcli::Configuration.DkimSigner.FileIO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DkimSigner.Tests
{
	[TestClass]
	public class ReleasePackageTests
	{
		private const string AgentFile = @"Src\Exchange.DkimSigner\bin\Release\ExchangeDkimSigner.dll";

		private string workDir;
		private string extractedRoot;

		[TestInitialize]
		public void Initialize()
		{
			workDir = Path.Combine(Path.GetTempPath(), "DkimSigner.Tests-" + Guid.NewGuid());
			Directory.CreateDirectory(workDir);
		}

		[TestCleanup]
		public void Cleanup()
		{
			Directory.Delete(workDir, true);
			if (extractedRoot != null)
			{
				ReleasePackage.DeleteExtracted(extractedRoot);
			}
		}

		[TestMethod]
		public void Extract_ZipAlreadyExtractedNextToIt_Succeeds()
		{
			string zip = CreateZip("dkim-exchange-1.0.0/" + AgentFile.Replace('\\', '/'));
			// What "Extract All" in Windows Explorer suggests
			string userDir = Path.Combine(workDir, Path.GetFileNameWithoutExtension(zip));
			ZipFile.ExtractToDirectory(zip, userDir);

			extractedRoot = ReleasePackage.Extract(zip);

			Assert.AreEqual("dkim-exchange-1.0.0", Path.GetFileName(extractedRoot));
			Assert.IsTrue(File.Exists(Path.Combine(extractedRoot, AgentFile)));
			Assert.IsFalse(extractedRoot.StartsWith(workDir, StringComparison.OrdinalIgnoreCase), "Extracted next to the zip");
		}

		[TestMethod]
		public void Extract_ModuleFolder_Succeeds()
		{
			string zip = CreateZip("DkimSigner/DkimSigner.psd1", "DkimSigner/ExchangeDkimSigner.dll");

			extractedRoot = ReleasePackage.Extract(zip);

			Assert.AreEqual("DkimSigner", Path.GetFileName(extractedRoot));
			Assert.IsTrue(File.Exists(Path.Combine(extractedRoot, "DkimSigner.psd1")));
			Assert.IsTrue(File.Exists(Path.Combine(extractedRoot, "ExchangeDkimSigner.dll")));
		}

		[TestMethod]
		public void Extract_FilesAtZipRoot_Succeeds()
		{
			string zip = CreateZip("Configuration.DkimSigner.exe", "ExchangeDkimSigner.dll");

			extractedRoot = ReleasePackage.Extract(zip);

			Assert.IsTrue(File.Exists(Path.Combine(extractedRoot, "Configuration.DkimSigner.exe")));
			Assert.IsTrue(File.Exists(Path.Combine(extractedRoot, "ExchangeDkimSigner.dll")));
			Assert.IsFalse(extractedRoot.StartsWith(workDir, StringComparison.OrdinalIgnoreCase), "Extracted next to the zip");
		}

		[TestMethod]
		public void Extract_NoSingleRootDirectory_ThrowsAndCleansUp()
		{
			string zip = CreateZip("first/a.txt", "second/b.txt");
			AssertThrowsAndCleansUp(zip);
		}

		[TestMethod]
		public void Extract_EntryOutsideRoot_ThrowsAndCleansUp()
		{
			string zip = CreateZip("package/a.txt", "../escape.txt");
			AssertThrowsAndCleansUp(zip);
			Assert.IsFalse(File.Exists(Path.Combine(Path.GetTempPath(), "escape.txt")));
		}

		[TestMethod]
		public void Extract_NotAZipFile_ThrowsAndCleansUp()
		{
			string zip = Path.Combine(workDir, "broken.zip");
			File.WriteAllText(zip, "not a zip file");
			AssertThrowsAndCleansUp(zip);
		}

		[TestMethod]
		public void DeleteObsoleteLibraries_KeepsCurrentFilesSettingsAndKeys()
		{
			string[] keep = { "MimeKit.Core.dll", "settings.xml", "mykey.pem", "notes.txt", @"keys\example.pem", @"keys\other.dll" };
			string[] delete = { "MimeKit.dll", "old.PDB" };
			Directory.CreateDirectory(Path.Combine(workDir, "keys"));
			foreach (string file in keep.Concat(delete))
			{
				File.WriteAllText(Path.Combine(workDir, file), "test");
			}

			var failed = ReleasePackage.DeleteObsoleteLibraries(workDir, new[] { @"C:\package\mimekit.core.dll" });

			Assert.AreEqual(0, failed.Count);
			foreach (string file in keep)
			{
				Assert.IsTrue(File.Exists(Path.Combine(workDir, file)), file + " must be kept");
			}
			foreach (string file in delete)
			{
				Assert.IsFalse(File.Exists(Path.Combine(workDir, file)), file + " must be deleted");
			}
		}

		[TestMethod]
		public void DeleteObsoleteLibraries_FileInUse_IsReported()
		{
			string file = Path.Combine(workDir, "MimeKit.dll");
			using (File.Open(file, FileMode.Create, FileAccess.Write, FileShare.None))
			{
				CollectionAssert.AreEqual(new[] { file }, ReleasePackage.DeleteObsoleteLibraries(workDir, new string[0]));
			}
		}

		[TestMethod]
		public void DeleteExtracted_RemovesTemporaryFolder()
		{
			string root = ReleasePackage.Extract(CreateZip("package/a.txt"));

			ReleasePackage.DeleteExtracted(root);

			Assert.IsFalse(Directory.Exists(root));
			Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(root)));
		}

		[TestMethod]
		public void DeleteExtracted_FilesAtZipRoot_RemovesTemporaryFolder()
		{
			string root = ReleasePackage.Extract(CreateZip("Configuration.DkimSigner.exe"));

			ReleasePackage.DeleteExtracted(root);

			Assert.IsFalse(Directory.Exists(root));
		}

		[TestMethod]
		public void Verify_MatchingHash_Succeeds()
		{
			// SHA-256 of "abc", from FIPS 180-2
			ReleasePackage.Verify(WriteFile("abc"), "sha256:BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD");
		}

		[TestMethod]
		public void VerifyLocal_NoSumsFile_Succeeds()
		{
			ReleasePackage.VerifyLocal(WriteFile("abc"));
		}

		[TestMethod]
		public void VerifyLocal_MatchingSums_Succeeds()
		{
			string zip = WriteFile("abc");
			File.WriteAllText(Path.Combine(workDir, "SHA256SUMS.txt"),
				"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  file.zip\n");

			ReleasePackage.VerifyLocal(zip);
		}

		[TestMethod]
		public void VerifyLocal_WrongHash_Throws()
		{
			string zip = WriteFile("abd");
			File.WriteAllText(Path.Combine(workDir, "SHA256SUMS.txt"),
				"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  file.zip\n");

			Assert.ThrowsExactly<InvalidDataException>(() => ReleasePackage.VerifyLocal(zip));
		}

		[TestMethod]
		public void VerifyLocal_SumsWithoutEntry_Throws()
		{
			string zip = WriteFile("abc");
			File.WriteAllText(Path.Combine(workDir, "SHA256SUMS.txt"),
				"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  other.zip\n");

			Assert.ThrowsExactly<InvalidDataException>(() => ReleasePackage.VerifyLocal(zip));
		}

		[TestMethod]
		[DataRow("sha256:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", DisplayName = "Changed file")]
		[DataRow("sha256:", DisplayName = "Empty hash")]
		[DataRow("md5:900150983cd24fb0d6963f7d28e17f72", DisplayName = "Other algorithm")]
		[DataRow(null, DisplayName = "No hash")]
		public void Verify_NoMatch_Throws(string digest)
		{
			string file = WriteFile("abd");
			Assert.ThrowsExactly<InvalidDataException>(() => ReleasePackage.Verify(file, digest));
		}

		private string WriteFile(string content)
		{
			string file = Path.Combine(workDir, "file.zip");
			File.WriteAllText(file, content);
			return file;
		}

		private void AssertThrowsAndCleansUp(string zip)
		{
			// Use an empty temp directory, so that other programs can't affect the check
			string temp = Path.Combine(workDir, "temp");
			Directory.CreateDirectory(temp);
			string oldTmp = Environment.GetEnvironmentVariable("TMP");
			Environment.SetEnvironmentVariable("TMP", temp);
			try
			{
				Assert.ThrowsExactly<InvalidDataException>(() => ReleasePackage.Extract(zip));
			}
			finally
			{
				Environment.SetEnvironmentVariable("TMP", oldTmp);
			}
			Assert.AreEqual(0, Directory.GetFileSystemEntries(temp).Length, "Temp directory not cleaned up");
		}

		private string CreateZip(params string[] entries)
		{
			string zip = Path.Combine(workDir, "dkim-exchange-1.0.0.zip");
			using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
			{
				foreach (string entry in entries)
				{
					using (StreamWriter writer = new StreamWriter(archive.CreateEntry(entry).Open()))
					{
						writer.Write("test");
					}
				}
			}
			return zip;
		}
	}
}
