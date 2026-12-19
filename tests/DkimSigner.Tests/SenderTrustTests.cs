using System;
using System.IO;
using System.Text;
using Exchange.DkimSigner.Configuration;
using Exchange.DkimSigner.Helper;
using Microsoft.Exchange.Data.Transport.Email;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Agent = Exchange.DkimSigner.DkimSigner;

namespace DkimSigner.Tests
{
	[TestClass]
	public class SenderTrustTests
	{
		[TestMethod]
		[DataRow("X-MS-Exchange-Organization-AuthAs: Internal\r\n", true, DisplayName = "Internal")]
		[DataRow("x-ms-exchange-organization-authas: internal\r\n", true, DisplayName = "Internal, other case")]
		[DataRow("X-MS-Exchange-Organization-AuthAs: Anonymous\r\n", false, DisplayName = "Anonymous")]
		[DataRow("X-MS-Exchange-Organization-AuthAs: External\r\n", false, DisplayName = "External")]
		[DataRow("X-MS-Exchange-Organization-AuthAs: Partner\r\n", false, DisplayName = "Partner")]
		[DataRow("", false, DisplayName = "Header missing")]
		[DataRow("X-MS-Exchange-Organization-AuthAs: Internal\r\nX-MS-Exchange-Organization-AuthAs: Anonymous\r\n", false, DisplayName = "Conflicting headers")]
		public void IsInternal_ReadsExchangeHeader(string header, bool expected)
		{
			string mail = "From: a@example.com\r\nTo: b@example.org\r\nSubject: Test\r\n" + header + "\r\nBody\r\n";

			using (EmailMessage message = EmailMessage.Create(new MemoryStream(Encoding.ASCII.GetBytes(mail))))
			{
				Assert.AreEqual(expected, SenderTrust.IsInternal(SenderTrust.GetAuthAs(message)));
			}
		}

		[TestMethod]
		[DataRow(false, "Internal", true)]
		[DataRow(false, "Anonymous", true, DisplayName = "Default keeps signing anonymous mail")]
		[DataRow(false, "", true)]
		[DataRow(true, "Internal", true)]
		[DataRow(true, "Anonymous", false)]
		[DataRow(true, "", false)]
		public void MaySign_FollowsSetting(bool requireInternalSender, string authAs, bool expected)
		{
			var agent = new Agent();
			agent.UpdateSettings(new Settings { RequireInternalSender = requireInternalSender });

			Assert.AreEqual(expected, agent.MaySign("example.com", authAs, "<id@example.com>"));
		}

		[TestMethod]
		public void Settings_RequireInternalSender_IsOffForOldFilesAndSurvivesSaving()
		{
			string file = Path.Combine(Path.GetTempPath(), "DkimSigner.Tests-" + Guid.NewGuid() + ".xml");
			try
			{
				File.WriteAllText(file, "<?xml version=\"1.0\"?><Settings><Loglevel>3</Loglevel></Settings>");
				var settings = new Settings();
				Assert.IsTrue(settings.Load(file));
				Assert.IsFalse(settings.RequireInternalSender);

				settings.RequireInternalSender = true;
				settings.Save(file);

				var loaded = new Settings();
				Assert.IsTrue(loaded.Load(file));
				Assert.IsTrue(loaded.RequireInternalSender);
			}
			finally
			{
				File.Delete(file);
			}
		}

		[TestMethod]
		public void EventThrottle_LogsOncePerIntervalAndCountsTheRest()
		{
			DateTime now = new DateTime(2026, 1, 1);
			var throttle = new EventThrottle(TimeSpan.FromHours(1), () => now);

			Assert.IsTrue(throttle.ShouldLog("example.com", out int suppressed));
			Assert.AreEqual(0, suppressed);
			Assert.IsFalse(throttle.ShouldLog("example.com", out suppressed));
			Assert.IsFalse(throttle.ShouldLog("EXAMPLE.com", out suppressed));
			Assert.IsTrue(throttle.ShouldLog("example.org", out suppressed), "Other domains are counted separately");

			now = now.AddHours(1);
			Assert.IsTrue(throttle.ShouldLog("example.com", out suppressed));
			Assert.AreEqual(2, suppressed);
		}
	}
}
