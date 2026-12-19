extern alias dkimcli;
using dkimcli::Configuration.DkimSigner.FileIO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DkimSigner.Tests
{
	[TestClass]
	public class DkimDnsCheckTests
	{
		private const string Suggested = "v=DKIM1; k=rsa; p=ABC123";
		private const string Matching = "v=DKIM1; k=rsa; p=ABC123";
		private const string OtherKey = "v=DKIM1; k=rsa; p=ZZZ999";

		[TestMethod]
		public void Evaluate_PicksDkimRecordAmongOtherTxtValues()
		{
			DkimDnsCheckResult result = DkimDnsCheck.Evaluate(
				"s1._domainkey.example.com",
				new[] { "v=spf1 include:example.com ~all", Matching, "google-site-verification=abc" },
				Suggested);

			Assert.AreEqual(Matching, result.RecordText);
			Assert.AreEqual("DNS record public key is correct", result.StatusText);
			Assert.IsTrue(result.KeyMatches);
			Assert.IsTrue(result.StatusVisible);
		}

		[TestMethod]
		public void JoinTxtParts_KeepsLongPublicKeyTogether()
		{
			string part1 = "v=DKIM1; k=rsa; p=" + new string('A', 200);
			string part2 = new string('B', 200);
			string part3 = new string('C', 80);
			string joined = DkimDnsCheck.JoinTxtParts(new[] { part1, part2, part3 });

			Assert.AreEqual(part1 + part2 + part3, joined);

			DkimDnsCheckResult result = DkimDnsCheck.Evaluate(
				"fsck._domainkey.example.com",
				new[] { joined },
				"v=DKIM1; k=rsa; p=" + new string('A', 200) + new string('B', 200) + new string('C', 80));

			Assert.AreEqual("DNS record public key is correct", result.StatusText);
			Assert.IsTrue(result.KeyMatches);
		}

		[TestMethod]
		public void Evaluate_NoRecord_ReportsMissingName()
		{
			DkimDnsCheckResult result = DkimDnsCheck.Evaluate(
				"s1._domainkey.example.com",
				new string[0],
				Suggested);

			Assert.AreEqual("No record found for s1._domainkey.example.com", result.RecordText);
			Assert.IsFalse(result.StatusVisible);
			Assert.IsFalse(result.KeyMatches);
		}

		[TestMethod]
		public void Evaluate_DifferentPublicKey_DoesNotMatch()
		{
			DkimDnsCheckResult result = DkimDnsCheck.Evaluate(
				"s1._domainkey.example.com",
				new[] { OtherKey },
				Suggested);

			Assert.AreEqual(OtherKey, result.RecordText);
			Assert.AreEqual("DNS record public key does not match", result.StatusText);
			Assert.IsFalse(result.KeyMatches);
			Assert.IsTrue(result.StatusVisible);
		}
	}
}
