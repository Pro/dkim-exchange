using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Principal;
using Configuration.DkimSigner;
using Exchange.DkimSigner.Configuration;
using Exchange.DkimSigner.Helper;

namespace Configuration.DkimSigner.Cli
{
	/// <summary>
	/// Packs settings.xml and private keys so the same configuration can be imported on another server.
	/// </summary>
	internal static class ConfigPackage
	{
		/// <summary>
		/// File name used when export is called without a path: dkim-config-{datetime}-{hostname}-{samaccountname}.zip.
		/// The timestamp is UTC, includes seconds, and ends with Z. The last part is the sAMAccountName of the caller.
		/// </summary>
		public static string DefaultFileName()
		{
			string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "Z";
			return "dkim-config-" + stamp + "-" + SafeHostName() + "-" + SafeSamAccountName() + ".zip";
		}

		/// <summary>
		/// Write settings and the keys they use to a zip file. Returns the full path of the zip.
		/// </summary>
		public static string Export(string root, string outputPath)
		{
			string settingsPath = Path.Combine(root, Constants.DkimSignerSettingsFile);
			if (!File.Exists(settingsPath))
			{
				throw new FileNotFoundException("Could not find settings.xml in " + root);
			}

			Settings settings = LoadSettings(root);
			string zipPath = ResolveExportPath(outputPath);
			string stage = Path.Combine(Path.GetTempPath(), "dkim-config-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(stage);
			try
			{
				string keysStage = Path.Combine(stage, Constants.DkimSignerKeysFolder);
				Directory.CreateDirectory(keysStage);
				foreach (DomainElement domain in settings.Domains ?? new List<DomainElement>())
				{
					string source = ResolveKeyPath(root, domain.PrivateKeyFile);
					KeyHelper.ParsePrivateKey(source);
					string relative = RelativeKeyPath(root, source, domain.PrivateKeyFile);
					string destination = Path.Combine(keysStage, relative);
					string destinationDirectory = Path.GetDirectoryName(destination);
					if (!string.IsNullOrEmpty(destinationDirectory))
					{
						Directory.CreateDirectory(destinationDirectory);
					}

					File.Copy(source, destination, true);
					if (File.Exists(source + ".pub"))
					{
						File.Copy(source + ".pub", destination + ".pub", true);
					}

					domain.PrivateKeyFile = relative;
				}

				if (!settings.Save(Path.Combine(stage, Constants.DkimSignerSettingsFile)))
				{
					throw new IOException("Could not save settings.xml");
				}

				string directory = Path.GetDirectoryName(zipPath);
				if (!string.IsNullOrEmpty(directory))
				{
					Directory.CreateDirectory(directory);
				}

				if (File.Exists(zipPath))
				{
					File.Delete(zipPath);
				}

				ZipFile.CreateFromDirectory(stage, zipPath, CompressionLevel.Optimal, false);
				return zipPath;
			}
			finally
			{
				TryDeleteDirectory(stage);
			}
		}

		/// <summary>
		/// Replace settings and keys in root with the contents of a configuration zip.
		/// </summary>
		public static void Import(string root, string zipPath, int? logLevel)
		{
			if (!File.Exists(zipPath))
			{
				throw new FileNotFoundException("Could not find " + zipPath);
			}

			string stage = Path.Combine(Path.GetTempPath(), "dkim-config-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(stage);
			try
			{
				ExtractSafe(zipPath, stage);
				string settingsPath = Path.Combine(stage, Constants.DkimSignerSettingsFile);
				if (!File.Exists(settingsPath))
				{
					throw new InvalidDataException("The configuration zip does not contain settings.xml.");
				}

				Settings settings = new Settings();
				settings.InitHeadersToSign();
				if (!settings.Load(settingsPath))
				{
					throw new InvalidDataException("Could not load settings.xml from the configuration zip.");
				}

				if (logLevel.HasValue)
				{
					settings.Loglevel = logLevel.Value;
				}

				string keysRoot = Path.Combine(root, Constants.DkimSignerKeysFolder);
				Directory.CreateDirectory(keysRoot);
				foreach (DomainElement domain in settings.Domains ?? new List<DomainElement>())
				{
					string relative = ImportKeyPath(stage, domain.PrivateKeyFile);
					string source = Path.Combine(stage, Constants.DkimSignerKeysFolder, relative);
					KeyHelper.ParsePrivateKey(source);
					string destination = Path.Combine(keysRoot, relative);
					string destinationDirectory = Path.GetDirectoryName(destination);
					if (!string.IsNullOrEmpty(destinationDirectory))
					{
						Directory.CreateDirectory(destinationDirectory);
					}

					File.Copy(source, destination, true);
					if (File.Exists(source + ".pub"))
					{
						File.Copy(source + ".pub", destination + ".pub", true);
					}

					domain.PrivateKeyFile = relative;
				}

				Directory.CreateDirectory(root);
				if (!settings.Save(Path.Combine(root, Constants.DkimSignerSettingsFile)))
				{
					throw new IOException("Could not save settings.xml");
				}

				FileIO.KeyFolder.Protect(keysRoot);
			}
			finally
			{
				TryDeleteDirectory(stage);
			}
		}

		private static Settings LoadSettings(string root)
		{
			Settings settings = new Settings();
			settings.InitHeadersToSign();
			string path = Path.Combine(root, Constants.DkimSignerSettingsFile);
			if (!settings.Load(path))
			{
				throw new InvalidOperationException("Could not load " + path);
			}

			return settings;
		}

		private static string ResolveExportPath(string outputPath)
		{
			if (string.IsNullOrEmpty(outputPath))
			{
				return Path.GetFullPath(DefaultFileName());
			}

			string full = Path.GetFullPath(outputPath);
			if (Directory.Exists(full))
			{
				return Path.Combine(full, DefaultFileName());
			}

			return full;
		}

		private static string ResolveKeyPath(string root, string key)
		{
			if (string.IsNullOrEmpty(key))
			{
				throw new InvalidOperationException("A domain has no private key file.");
			}

			string path = Path.IsPathRooted(key) ? key : Path.Combine(root, Constants.DkimSignerKeysFolder, key);
			if (!File.Exists(path))
			{
				throw new FileNotFoundException("Could not find private key " + path);
			}

			return Path.GetFullPath(path);
		}

		private static string RelativeKeyPath(string root, string absoluteKey, string configured)
		{
			string keysRoot = Path.GetFullPath(Path.Combine(root, Constants.DkimSignerKeysFolder));
			if (!keysRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				keysRoot += Path.DirectorySeparatorChar;
			}

			if (absoluteKey.StartsWith(keysRoot, StringComparison.OrdinalIgnoreCase))
			{
				return absoluteKey.Substring(keysRoot.Length);
			}

			if (!Path.IsPathRooted(configured) && configured.IndexOf("..", StringComparison.Ordinal) < 0)
			{
				return configured;
			}

			return Path.GetFileName(absoluteKey);
		}

		private static string ImportKeyPath(string stage, string configured)
		{
			if (string.IsNullOrEmpty(configured))
			{
				throw new InvalidDataException("A domain in the configuration zip has no private key file.");
			}

			string relative = configured;
			if (Path.IsPathRooted(configured))
			{
				relative = Path.GetFileName(configured);
			}

			if (relative.IndexOf("..", StringComparison.Ordinal) >= 0)
			{
				throw new InvalidDataException("The configuration zip contains a key path outside the keys folder: " + configured);
			}

			string source = Path.GetFullPath(Path.Combine(stage, Constants.DkimSignerKeysFolder, relative));
			string keysRoot = Path.GetFullPath(Path.Combine(stage, Constants.DkimSignerKeysFolder));
			if (!keysRoot.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				keysRoot += Path.DirectorySeparatorChar;
			}

			if (!source.StartsWith(keysRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(source))
			{
				throw new FileNotFoundException("The configuration zip is missing private key " + relative);
			}

			return relative;
		}

		private static void ExtractSafe(string zipPath, string extractPath)
		{
			string root = Path.GetFullPath(extractPath);
			if (!root.EndsWith(Path.DirectorySeparatorChar.ToString()))
			{
				root += Path.DirectorySeparatorChar;
			}

			using (ZipArchive archive = ZipFile.OpenRead(zipPath))
			{
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
					if (Path.IsPathRooted(relative))
					{
						throw new InvalidDataException("The configuration zip contains a path outside the package.");
					}

					string destination = Path.GetFullPath(Path.Combine(extractPath, relative));
					if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
						!string.Equals(destination, Path.GetFullPath(extractPath), StringComparison.OrdinalIgnoreCase))
					{
						throw new InvalidDataException("The configuration zip contains a path outside the package.");
					}

					if (string.IsNullOrEmpty(entry.Name))
					{
						Directory.CreateDirectory(destination);
						continue;
					}

					string directory = Path.GetDirectoryName(destination);
					if (!string.IsNullOrEmpty(directory))
					{
						Directory.CreateDirectory(directory);
					}

					entry.ExtractToFile(destination, true);
				}
			}
		}

		private static string SafeHostName()
		{
			return SafeFileNamePart(Environment.MachineName, "host");
		}

		private static string SafeSamAccountName()
		{
			return SafeFileNamePart(CallerSamAccountName(), "user");
		}

		private static string CallerSamAccountName()
		{
			try
			{
				WindowsIdentity identity = WindowsIdentity.GetCurrent();
				if (identity != null && !string.IsNullOrEmpty(identity.Name))
				{
					string name = identity.Name;
					int slash = name.LastIndexOf('\\');
					if (slash >= 0 && slash < name.Length - 1)
					{
						return name.Substring(slash + 1);
					}

					return name;
				}
			}
			catch (Exception)
			{
			}

			return Environment.UserName;
		}

		private static string SafeFileNamePart(string value, string fallback)
		{
			if (string.IsNullOrEmpty(value))
			{
				value = fallback;
			}

			char[] invalid = Path.GetInvalidFileNameChars();
			return new string(value.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
		}

		private static void TryDeleteDirectory(string path)
		{
			try
			{
				if (Directory.Exists(path))
				{
					Directory.Delete(path, true);
				}
			}
			catch (IOException)
			{
			}
			catch (UnauthorizedAccessException)
			{
			}
		}
	}
}
