using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using Configuration.DkimSigner;
using Configuration.DkimSigner.FileIO;
using Exchange.DkimSigner.Configuration;
using Exchange.DkimSigner.Helper;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.OpenSsl;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace Configuration.DkimSigner.Cli
{
	/// <summary>
	/// Command-line operations that reuse the settings, key, package, and DNS helpers.
	/// </summary>
	public static class CliApp
	{
		/// <summary>
		/// Runs one command. Exit code 0 is success, 1 is an operation error, and 2 is a usage error.
		/// </summary>
		public static int Run(string[] args, TextWriter output, TextWriter error)
		{
			try
			{
				CliArguments parsed = CliArguments.Parse(args);
				if (parsed.Command == "help" || parsed.Command == null)
				{
					WriteHelp(output);
					return parsed.Command == null && args != null && args.Length > 0 ? 2 : 0;
				}

				string root = parsed.Get("root", Constants.DkimSignerPath);
				switch (parsed.Command)
				{
					case "config":
						return RunConfig(parsed, root, output);
					case "domain":
						return RunDomain(parsed, root, output);
					case "key":
						return RunKey(parsed, root, output);
					case "dns":
						return RunDns(parsed, root, output);
					case "package":
						return RunPackage(parsed, output);
					case "keys":
						return RunKeys(parsed, root, output);
					default:
						error.WriteLine("Unknown command: " + parsed.Command);
						WriteHelp(error);
						return 2;
				}
			}
			catch (CliUsageException ex)
			{
				error.WriteLine(ex.Message);
				return 2;
			}
			catch (Exception ex)
			{
				error.WriteLine(ex.Message);
				return 1;
			}
		}

		private static int RunConfig(CliArguments parsed, string root, TextWriter output)
		{
			Settings settings = LoadSettings(root);
			if (parsed.Action == "show" || parsed.Action == null)
			{
				WriteSettings(settings, output);
				return 0;
			}

			if (parsed.Action == "export")
			{
				output.WriteLine(ConfigPackage.Export(root, parsed.Get("out")));
				return 0;
			}

			if (parsed.Action == "import")
			{
				int? logLevel = null;
				if (parsed.Has("log-level"))
				{
					logLevel = ParseInt(parsed.Get("log-level"), "log-level", 0, 4);
				}

				ConfigPackage.Import(root, parsed.Require("zip"), logLevel);
				WriteSettings(LoadSettings(root), output);
				return 0;
			}

			if (parsed.Action != "set")
			{
				throw new CliUsageException("Use config show, config set, config export, or config import.");
			}

			if (parsed.Has("log-level"))
			{
				settings.Loglevel = ParseInt(parsed.Get("log-level"), "log-level", 0, 4);
			}

			if (parsed.Has("algorithm"))
			{
				settings.SigningAlgorithm = ParseEnum<DkimAlgorithmKind>(parsed.Get("algorithm"), "algorithm");
			}

			if (parsed.Has("header-canonicalization"))
			{
				settings.HeaderCanonicalization = ParseEnum<DkimCanonicalizationKind>(parsed.Get("header-canonicalization"), "header-canonicalization");
			}

			if (parsed.Has("body-canonicalization"))
			{
				settings.BodyCanonicalization = ParseEnum<DkimCanonicalizationKind>(parsed.Get("body-canonicalization"), "body-canonicalization");
			}

			if (parsed.Has("require-internal-sender"))
			{
				settings.RequireInternalSender = ParseBool(parsed.Get("require-internal-sender"), "require-internal-sender");
			}

			if (parsed.Has("headers"))
			{
				settings.HeadersToSign = parsed.Get("headers").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
					.Select(header => header.Trim())
					.Where(header => header.Length > 0)
					.ToList();
			}

			SaveSettings(root, settings);
			WriteSettings(settings, output);
			return 0;
		}

		private static int RunDomain(CliArguments parsed, string root, TextWriter output)
		{
			Settings settings = LoadSettings(root);
			if (parsed.Action == "list" || parsed.Action == null)
			{
				foreach (DomainElement domain in settings.Domains)
				{
					output.WriteLine(domain.Domain + "\t" + domain.Selector + "\t" + domain.PrivateKeyFile);
				}

				return 0;
			}

			string domainName = parsed.Require("domain");
			if (parsed.Action == "remove")
			{
				int removed = settings.Domains.RemoveAll(item => string.Equals(item.Domain, domainName, StringComparison.OrdinalIgnoreCase));
				if (removed == 0)
				{
					throw new InvalidOperationException("Domain is not configured: " + domainName);
				}

				SaveSettings(root, settings);
				output.WriteLine("Removed " + domainName);
				return 0;
			}

			if (parsed.Action != "set")
			{
				throw new CliUsageException("Use domain list, domain set, or domain remove.");
			}

			string selector = parsed.Require("selector");
			if (!SelectorName.IsValid(selector))
			{
				throw new InvalidOperationException("Selector is not a valid DKIM selector: " + selector);
			}

			string key = parsed.Require("key");
			string keyPath = ResolveKeyPath(root, key);
			KeyHelper.ParsePrivateKey(keyPath);

			DomainElement existing = settings.Domains.FirstOrDefault(item => string.Equals(item.Domain, domainName, StringComparison.OrdinalIgnoreCase));
			if (existing == null)
			{
				settings.Domains.Add(new DomainElement(domainName, selector, key));
			}
			else
			{
				existing.Selector = selector;
				existing.PrivateKeyFile = key;
			}

			SaveSettings(root, settings);
			output.WriteLine(domainName + "\t" + selector + "\t" + key);
			return 0;
		}

		private static int RunKey(CliArguments parsed, string root, TextWriter output)
		{
			if (parsed.Action == "generate")
			{
				string path = parsed.Require("out");
				if (!Path.IsPathRooted(path))
				{
					path = Path.Combine(root, Constants.DkimSignerKeysFolder, path);
				}

				int bits = parsed.Has("bits") ? ParseInt(parsed.Get("bits"), "bits", 1024, 4096) : 2048;
				GenerateKey(path, bits);
				output.WriteLine(path);
				output.WriteLine(SuggestedRecord(path));
				return 0;
			}

			if (parsed.Action == "dns")
			{
				string path = ResolveKeyPath(root, parsed.Require("key"));
				output.WriteLine(SuggestedRecord(path));
				return 0;
			}

			throw new CliUsageException("Use key generate or key dns.");
		}

		private static int RunDns(CliArguments parsed, string root, TextWriter output)
		{
			if (parsed.Action != "check")
			{
				throw new CliUsageException("Use dns check.");
			}

			string domain = parsed.Require("domain");
			string selector = parsed.Require("selector");
			string suggested = parsed.Has("record") ? parsed.Get("record") : SuggestedRecord(ResolveDomainKey(root, domain, parsed.Get("key")));
			List<IPAddress> servers = parsed.GetAll("server").Select(IPAddress.Parse).ToList();
			DkimDnsCheckResult result = DkimDnsCheck.CheckAsync(selector, domain, suggested, servers).GetAwaiter().GetResult();
			output.WriteLine(result.RecordText);
			if (result.StatusVisible)
			{
				output.WriteLine(result.StatusText);
			}

			return result.KeyMatches ? 0 : 1;
		}

		private static int RunPackage(CliArguments parsed, TextWriter output)
		{
			string zip = parsed.Require("zip");
			if (parsed.Action == "verify")
			{
				if (parsed.Has("digest"))
				{
					ReleasePackage.Verify(zip, parsed.Get("digest"));
				}
				else
				{
					ReleasePackage.VerifyLocal(zip);
				}

				output.WriteLine("Package hash is accepted.");
				return 0;
			}

			if (parsed.Action == "extract")
			{
				ReleasePackage.VerifyLocal(zip);
				output.WriteLine(ReleasePackage.Extract(zip));
				return 0;
			}

			if (parsed.Action == "cleanup")
			{
				string program = parsed.Require("program");
				string package = parsed.Require("package");
				List<string> files = Directory.GetFiles(package, "*", SearchOption.AllDirectories).ToList();
				foreach (string failed in ReleasePackage.DeleteObsoleteLibraries(program, files))
				{
					output.WriteLine(failed);
				}

				return 0;
			}

			if (parsed.Action == "discard")
			{
				ReleasePackage.DeleteExtracted(parsed.Require("path"));
				return 0;
			}

			throw new CliUsageException("Use package verify, extract, cleanup, or discard.");
		}

		private static int RunKeys(CliArguments parsed, string root, TextWriter output)
		{
			if (parsed.Action != "protect")
			{
				throw new CliUsageException("Use keys protect.");
			}

			string path = parsed.Get("path", Path.Combine(root, Constants.DkimSignerKeysFolder));
			KeyFolder.Protect(path);
			output.WriteLine(path);
			return 0;
		}

		private static Settings LoadSettings(string root)
		{
			Settings settings = new Settings();
			settings.InitHeadersToSign();
			string path = Path.Combine(root, Constants.DkimSignerSettingsFile);
			if (File.Exists(path) && !settings.Load(path))
			{
				throw new InvalidOperationException("Could not load " + path);
			}

			return settings;
		}

		private static void SaveSettings(string root, Settings settings)
		{
			Directory.CreateDirectory(root);
			if (!settings.Save(Path.Combine(root, Constants.DkimSignerSettingsFile)))
			{
				throw new IOException("Could not save settings.xml");
			}
		}

		private static void WriteSettings(Settings settings, TextWriter output)
		{
			output.WriteLine("Loglevel=" + settings.Loglevel);
			output.WriteLine("SigningAlgorithm=" + settings.SigningAlgorithm);
			output.WriteLine("HeaderCanonicalization=" + settings.HeaderCanonicalization);
			output.WriteLine("BodyCanonicalization=" + settings.BodyCanonicalization);
			output.WriteLine("RequireInternalSender=" + settings.RequireInternalSender);
			output.WriteLine("HeadersToSign=" + string.Join(",", settings.HeadersToSign ?? new List<string>()));
		}

		private static string ResolveDomainKey(string root, string domain, string key)
		{
			if (!string.IsNullOrEmpty(key))
			{
				return ResolveKeyPath(root, key);
			}

			Settings settings = LoadSettings(root);
			DomainElement match = settings.Domains.FirstOrDefault(item => string.Equals(item.Domain, domain, StringComparison.OrdinalIgnoreCase));
			if (match == null)
			{
				throw new InvalidOperationException("Domain is not configured: " + domain);
			}

			return match.PrivateKeyPathAbsolute(root);
		}

		private static string ResolveKeyPath(string root, string key)
		{
			return Path.IsPathRooted(key) ? key : Path.Combine(root, Constants.DkimSignerKeysFolder, key);
		}

		private static void GenerateKey(string path, int bits)
		{
			string directory = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directory))
			{
				Directory.CreateDirectory(directory);
			}

			RsaKeyPairGenerator generator = new RsaKeyPairGenerator();
			generator.Init(new KeyGenerationParameters(new SecureRandom(), bits));
			AsymmetricCipherKeyPair pair = generator.GenerateKeyPair();
			using (StreamWriter file = new StreamWriter(path))
			{
				PemWriter writer = new PemWriter(file);
				writer.WriteObject(pair);
			}

			using (StreamWriter file = new StreamWriter(path + ".pub"))
			{
				PemWriter writer = new PemWriter(file);
				writer.WriteObject(pair.Public);
			}
		}

		private static string SuggestedRecord(string keyPath)
		{
			AsymmetricKeyParameter publicKey = KeyHelper.ParsePublicKey(keyPath);
			SubjectPublicKeyInfo publicKeyInfo = SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(publicKey);
			string encoded = Convert.ToBase64String(publicKeyInfo.ToAsn1Object().GetDerEncoded());
			return "v=DKIM1; k=rsa; p=" + encoded;
		}

		private static int ParseInt(string value, string name, int minimum, int maximum)
		{
			int parsed;
			if (!int.TryParse(value, out parsed) || parsed < minimum || parsed > maximum)
			{
				throw new CliUsageException(name + " must be an integer from " + minimum + " to " + maximum + ".");
			}

			return parsed;
		}

		private static bool ParseBool(string value, string name)
		{
			if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || value == "1")
			{
				return true;
			}

			if (string.Equals(value, "false", StringComparison.OrdinalIgnoreCase) || value == "0")
			{
				return false;
			}

			throw new CliUsageException(name + " must be true or false.");
		}

		private static T ParseEnum<T>(string value, string name) where T : struct
		{
			T parsed;
			if (!Enum.TryParse(value, true, out parsed) || !Enum.IsDefined(typeof(T), parsed))
			{
				throw new CliUsageException(name + " is not a known value: " + value);
			}

			return parsed;
		}

		private static void WriteHelp(TextWriter output)
		{
			output.WriteLine("DkimSigner.Cli.dll <command> [options]");
			output.WriteLine("  config show|set [--root path] [--log-level 0-4] [--algorithm RsaSha256] [--header-canonicalization Relaxed] [--body-canonicalization Relaxed] [--require-internal-sender false] [--headers From,Subject]");
			output.WriteLine("  config export [--root path] [--out file] | config import --zip file [--root path] [--log-level 0-4]");
			output.WriteLine("  domain list|set|remove [--root path] --domain name [--selector selector] [--key file]");
			output.WriteLine("  key generate --out file [--bits 2048] | key dns --key file");
			output.WriteLine("  dns check --domain name --selector selector [--key file] [--record text] [--server address]");
			output.WriteLine("  package verify|extract --zip file [--digest sha256:...]");
			output.WriteLine("  package cleanup --program path --package path");
			output.WriteLine("  package discard --path extracted-root");
			output.WriteLine("  keys protect [--root path] [--path keys]");
		}
	}
}
