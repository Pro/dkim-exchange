using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Exchange.DkimSigner;
using Exchange.DkimSigner.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Agent = Exchange.DkimSigner.DkimSigner;

namespace DkimSigner.Tests
{
	/// <summary>
	/// An exception on a background thread would end the Exchange transport process, so loading settings and
	/// logging must never throw, and a bad settings file must not replace working settings.
	/// </summary>
	[TestClass]
	[DoNotParallelize]
	public class AgentSettingsTests
	{
		private static readonly string AgentDir = Path.GetDirectoryName(typeof(Agent).Assembly.Location);
		private static readonly string SettingsFile = Path.Combine(AgentDir, "settings.xml");
		private static readonly string KeyFile = Path.Combine(AgentDir, "TestData", "private.pem");

		[TestInitialize]
		[TestCleanup]
		public void DeleteSettings()
		{
			File.Delete(SettingsFile);
			File.Delete(SettingsFile + ".tmp");
		}

		[TestMethod]
		public void Logger_EventLogRejectsEntry_DoesNotThrow()
		{
			int oldLevel = Logger.LogLevel;
			Logger.LogLevel = 4;
			try
			{
				// Without administrator rights the event source is missing, and the message is over the limit
				Logger.LogError(new string('x', 100000));
			}
			finally
			{
				Logger.LogLevel = oldLevel;
			}
		}

		[TestMethod]
		public void UpdateSettings_DuplicateDomain_KeepsAllDomains()
		{
			var agent = new Agent();

			agent.UpdateSettings(CreateSettings("example.com", "EXAMPLE.com", "example.org"));

			CollectionAssert.AreEquivalent(new[] { "example.com", "example.org" }, agent.GetDomains().Keys.ToArray());
		}

		[TestMethod]
		public void UpdateSettings_HeaderNames_IgnoresUnknownAndAcceptsHyphens()
		{
			var agent = new Agent();
			Settings settings = CreateSettings("example.com");
			settings.HeadersToSign.Clear();
			settings.HeadersToSign.AddRange(new[] { "Message-ID", "Subjectt", "Date" });

			agent.UpdateSettings(settings);

			var headers = (MimeKit.HeaderId[])typeof(Agent).GetField("eligibleHeaders", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(agent);
			CollectionAssert.AreEquivalent(new[] { MimeKit.HeaderId.MessageId, MimeKit.HeaderId.Date, MimeKit.HeaderId.From }, headers);
		}

		[TestMethod]
		public void UpdateSettings_MissingKeyFile_SkipsOnlyThatDomain()
		{
			var agent = new Agent();
			Settings settings = CreateSettings("example.com", "example.org");
			settings.Domains[0].PrivateKeyFile = "does-not-exist.pem";

			agent.UpdateSettings(settings);

			CollectionAssert.AreEquivalent(new[] { "example.org" }, agent.GetDomains().Keys.ToArray());
		}

		[TestMethod]
		public void UpdateSettings_AllKeysMissing_KeepsPreviousDomains()
		{
			var agent = new Agent();
			agent.UpdateSettings(CreateSettings("example.com"));
			Settings missingKeys = CreateSettings("example.org");
			missingKeys.Domains[0].PrivateKeyFile = "does-not-exist.pem";

			Assert.ThrowsExactly<InvalidOperationException>(() => agent.UpdateSettings(missingKeys));

			CollectionAssert.AreEquivalent(new[] { "example.com" }, agent.GetDomains().Keys.ToArray());
		}

		[TestMethod]
		public void UpdateSettings_NoDomainsConfigured_ClearsDomains()
		{
			var agent = new Agent();
			agent.UpdateSettings(CreateSettings("example.com"));

			agent.UpdateSettings(CreateSettings());

			Assert.AreEqual(0, agent.GetDomains().Count);
		}

		[TestMethod]
		public void UpdateSettings_InvalidSettings_KeepsPreviousDomains()
		{
			var agent = new Agent();
			agent.UpdateSettings(CreateSettings("example.com"));
			Settings invalid = CreateSettings("example.org");
			invalid.SigningAlgorithm = (DkimAlgorithmKind)99;

			Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => agent.UpdateSettings(invalid));

			CollectionAssert.AreEquivalent(new[] { "example.com" }, agent.GetDomains().Keys.ToArray());
		}

		[TestMethod]
		public void Save_FileIsBeingRead_ReplacesItAndLeavesNoTempFile()
		{
			CreateSettings("example.com").Save(SettingsFile);

			// Opened the same way as in Settings.Load
			using (new FileStream(SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
			{
				CreateSettings("example.org").Save(SettingsFile);
			}

			var loaded = new Settings();
			Assert.IsTrue(loaded.Load(SettingsFile));
			Assert.AreEqual("example.org", loaded.Domains.Single().Domain);
			Assert.IsFalse(File.Exists(SettingsFile + ".tmp"));
		}

		[TestMethod]
		public void Factory_BrokenSettingsFile_StillLoadsAndPicksUpFixedFile()
		{
			File.WriteAllText(SettingsFile, "<?xml version=\"1.0\"?><Settings><Loglevel>3</Log");

			var factory = new DkimSigningRoutingAgentFactory();
			try
			{
				Assert.AreEqual(0, GetAgent(factory).GetDomains().Count);

				CreateSettings("example.com").Save(SettingsFile);
				WaitForDomain(factory, "example.com");

				// Replacing an existing, valid file must be noticed as well
				CreateSettings("example.org").Save(SettingsFile);
				WaitForDomain(factory, "example.org");
			}
			finally
			{
				StopWatching(factory);
			}
		}

		[TestMethod]
		public void Factory_SettingsFileBreaksLater_KeepsPreviousSettings()
		{
			CreateSettings("example.com").Save(SettingsFile);

			var factory = new DkimSigningRoutingAgentFactory();
			try
			{
				MethodInfo onChanged = typeof(DkimSigningRoutingAgentFactory).GetMethod("OnChanged", BindingFlags.NonPublic | BindingFlags.Instance);
				StopWatching(factory);
				File.WriteAllText(SettingsFile, "<?xml version=\"1.0\"?><Settings><Loglevel>3</Log");

				onChanged.Invoke(factory, new object[] { this, null });

				CollectionAssert.AreEquivalent(new[] { "example.com" }, GetAgent(factory).GetDomains().Keys.ToArray());
			}
			finally
			{
				StopWatching(factory);
			}
		}

		[TestMethod]
		public void Factory_AllKeysMissing_KeepsPreviousSettings()
		{
			CreateSettings("example.com").Save(SettingsFile);

			var factory = new DkimSigningRoutingAgentFactory();
			try
			{
				MethodInfo onChanged = typeof(DkimSigningRoutingAgentFactory).GetMethod("OnChanged", BindingFlags.NonPublic | BindingFlags.Instance);
				StopWatching(factory);
				Settings missingKeys = CreateSettings("example.org");
				missingKeys.Domains[0].PrivateKeyFile = "does-not-exist.pem";
				missingKeys.Save(SettingsFile);

				onChanged.Invoke(factory, new object[] { this, null });

				CollectionAssert.AreEquivalent(new[] { "example.com" }, GetAgent(factory).GetDomains().Keys.ToArray());
			}
			finally
			{
				StopWatching(factory);
			}
		}

		private static Settings CreateSettings(params string[] domains)
		{
			var settings = new Settings();
			settings.InitHeadersToSign();
			settings.Domains.AddRange(domains.Select(domain => new DomainElement(domain, "test", KeyFile)));
			return settings;
		}

		private static void WaitForDomain(DkimSigningRoutingAgentFactory factory, string domain)
		{
			Stopwatch time = Stopwatch.StartNew();
			while (!GetAgent(factory).GetDomains().ContainsKey(domain))
			{
				Assert.IsTrue(time.Elapsed < TimeSpan.FromSeconds(15), "The agent did not load the new settings for " + domain);
				Thread.Sleep(20);
			}
		}

		private static Agent GetAgent(DkimSigningRoutingAgentFactory factory)
		{
			return (Agent)GetField(factory, "dkimSigner");
		}

		private static void StopWatching(DkimSigningRoutingAgentFactory factory)
		{
			((FileSystemWatcher)GetField(factory, "watcher")).Dispose();
		}

		private static object GetField(DkimSigningRoutingAgentFactory factory, string name)
		{
			return typeof(DkimSigningRoutingAgentFactory).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(factory);
		}
	}
}
