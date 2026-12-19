using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Configuration.DkimSigner;

namespace Configuration.DkimSigner.FileIO
{
	/// <summary>
	/// A release .zip file. Current packages put the program files at the zip root.
	/// Older 3.5.x packages used one root directory with Src\*\bin\Release.
	/// </summary>
	public static class ReleasePackage
	{
		/// <summary>
		/// Check that a downloaded package is complete and unchanged. Call this before extracting or running anything from it.
		/// </summary>
		/// <param name="zipFile">Path to the .zip file</param>
		/// <param name="digest">Expected hash in GitHub's format: "sha256:" and 64 hexadecimal digits</param>
		/// <exception cref="InvalidDataException">The hash is different, or there is no hash to compare with</exception>
		public static void Verify(string zipFile, string digest)
		{
			const string prefix = "sha256:";
			if (digest == null || !digest.StartsWith(prefix, StringComparison.Ordinal))
			{
				throw new InvalidDataException("There is no SHA-256 hash to check the downloaded package with. It will not be installed.");
			}

			string actual;
			using (SHA256 sha256 = SHA256.Create())
			using (Stream stream = File.OpenRead(zipFile))
			{
				actual = BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "");
			}

			string expected = digest.Substring(prefix.Length);
			if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("The downloaded package is damaged or was changed. It will not be installed.\nExpected SHA-256: " + expected.ToLowerInvariant() + "\nActual SHA-256: " + actual.ToLowerInvariant());
			}
		}

		/// <summary>
		/// Check a local package against SHA256SUMS.txt in the same folder, when that file is present.
		/// A missing sums file leaves the local install unchanged.
		/// </summary>
		/// <param name="zipFile">Path to the .zip file</param>
		/// <exception cref="InvalidDataException">The sums file is present, but it has no matching hash or the hash is different</exception>
		public static void VerifyLocal(string zipFile)
		{
			string directory = Path.GetDirectoryName(Path.GetFullPath(zipFile));
			if (directory == null)
			{
				return;
			}

			string sumsFile = Path.Combine(directory, "SHA256SUMS.txt");
			if (!File.Exists(sumsFile))
			{
				return;
			}

			string fileName = Path.GetFileName(zipFile);
			string expected = FindSha256(File.ReadAllLines(sumsFile), fileName);
			if (expected == null)
			{
				throw new InvalidDataException("SHA256SUMS.txt has no SHA-256 hash for " + fileName + ". The package will not be installed.");
			}

			Verify(zipFile, "sha256:" + expected);
		}

		private static string FindSha256(IEnumerable<string> lines, string fileName)
		{
			foreach (string line in lines)
			{
				string trimmed = line.Trim();
				if (trimmed.Length == 0 || trimmed[0] == '#')
				{
					continue;
				}

				string[] parts = trimmed.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
				if (parts.Length < 2)
				{
					continue;
				}

				string hash = parts[0];
				string name = parts[parts.Length - 1].TrimStart('*');
				if (hash.Length == 64 && IsHex(hash) && string.Equals(Path.GetFileName(name), fileName, StringComparison.OrdinalIgnoreCase))
				{
					return hash;
				}
			}

			return null;
		}

		private static bool IsHex(string value)
		{
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
				{
					return false;
				}
			}

			return true;
		}

		/// <summary>
		/// Delete libraries of older versions from the program folder. Only .dll and .pdb files directly in the folder are
		/// deleted, so settings, keys and other files that an administrator put there are safe.
		/// </summary>
		/// <param name="programPath">The program folder</param>
		/// <param name="packageFiles">Names or paths of the files in the installed version</param>
		/// <returns>Files that should have been deleted, but couldn't be</returns>
		public static List<string> DeleteObsoleteLibraries(string programPath, IEnumerable<string> packageFiles)
		{
			HashSet<string> current = new HashSet<string>(packageFiles.Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
			string[] extensions = { ".dll", ".pdb" };
			List<string> failed = new List<string>();

			foreach (string file in Directory.GetFiles(programPath))
			{
				if (current.Contains(Path.GetFileName(file)) || !extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
				{
					continue;
				}

				try
				{
					File.Delete(file);
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					failed.Add(file);
				}
			}

			return failed;
		}

		/// <summary>
		/// Delete the temporary folder that <see cref="Extract"/> created. Leftovers do no harm, so errors are ignored.
		/// </summary>
		/// <param name="extractedRoot">The path that Extract returned</param>
		public static void DeleteExtracted(string extractedRoot)
		{
			TryDelete(() => Directory.Delete(ExtractTempDirectory(extractedRoot), true));
		}

		/// <summary>
		/// The temporary directory that holds an extracted package.
		/// Files at the zip root extract into that directory. A single top folder sits inside it.
		/// </summary>
		private static string ExtractTempDirectory(string extractedRoot)
		{
			string full = Path.GetFullPath(extractedRoot);
			string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			string parent = Path.GetDirectoryName(full);
			if (parent != null && string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), temp, StringComparison.OrdinalIgnoreCase))
			{
				return full;
			}

			return parent;
		}

		private static void TryDelete(Action delete)
		{
			try
			{
				delete();
			}
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
			}
		}

		/// <summary>
		/// Extract the package to a new directory below the user's temp directory. Never extract next to the .zip
		/// file: the user may already have extracted it there, and extraction fails if a file exists.
		/// </summary>
		/// <param name="zipFile">Path to the .zip file</param>
		/// <returns>Path of the directory that contains the package files</returns>
		/// <exception cref="InvalidDataException">The file isn't a valid .zip file or isn't a DKIM Signer package</exception>
		public static string Extract(string zipFile)
		{
			string extractPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
			Directory.CreateDirectory(extractPath);

			try
			{
				EnsureEntriesStayInside(zipFile, extractPath);
				ZipFile.ExtractToDirectory(zipFile, extractPath);
				return FindPackageRoot(extractPath);
			}
			catch
			{
				try
				{
					Directory.Delete(extractPath, true);
				}
				catch (Exception)
				{
					// Keep the original error. A leftover temp directory does no harm.
				}

				throw;
			}
		}

		/// <summary>
		/// Find the folder with the program files. Current packages extract those files into
		/// <paramref name="extractPath"/>. Older packages used one top folder.
		/// </summary>
		public static string FindPackageRoot(string extractPath)
		{
			if (ContainsProgramFiles(extractPath))
			{
				return extractPath;
			}

			string[] directories = Directory.GetDirectories(extractPath);
			if (directories.Length == 1 && (ContainsProgramFiles(directories[0]) || Directory.GetFiles(extractPath).Length == 0))
			{
				return directories[0];
			}

			throw new InvalidDataException("The .zip file is not a valid DKIM Signer package. Please try again.");
		}

		/// <summary>
		/// True when the configuration tool or the agent is in this folder, or in the older Src layout.
		/// </summary>
		public static bool ContainsProgramFiles(string path)
		{
			return File.Exists(Path.Combine(path, "Configuration.DkimSigner.exe"))
				|| File.Exists(Path.Combine(path, Constants.DkimSignerAgentDll))
				|| File.Exists(Path.Combine(path, "DkimSigner.psd1"))
				|| File.Exists(Path.Combine(path, @"Src\Configuration.DkimSigner\bin\Release\Configuration.DkimSigner.exe"));
		}

		/// <summary>
		/// Reject archive entries that would be written outside the extract directory.
		/// </summary>
		private static void EnsureEntriesStayInside(string zipFile, string extractPath)
		{
			string root = Path.GetFullPath(extractPath);
			if (!root.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				root += Path.DirectorySeparatorChar;
			}

			using (ZipArchive archive = ZipFile.OpenRead(zipFile))
			{
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
					if (Path.IsPathRooted(relative))
					{
						throw new InvalidDataException("The .zip file contains a path outside the package. It will not be installed.");
					}

					string destination = Path.GetFullPath(Path.Combine(extractPath, relative));
					if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
						!string.Equals(destination, Path.GetFullPath(extractPath), StringComparison.OrdinalIgnoreCase))
					{
						throw new InvalidDataException("The .zip file contains a path outside the package. It will not be installed.");
					}
				}
			}
		}
	}
}
