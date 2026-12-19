extern alias dkimcli;
using dkimcli::Configuration.DkimSigner;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DkimSigner.Tests
{
	[TestClass]
	public class SelectorNameTests
	{
		[TestMethod]
		[DataRow("s1", true, DisplayName = "Short selector")]
		[DataRow("s1-2024", true, DisplayName = "Hyphen")]
		[DataRow("ex201302", true, DisplayName = "Letters and digits")]
		[DataRow("mail.s1", true, DisplayName = "Two labels")]
		[DataRow("S1-2024", true, DisplayName = "Upper case")]
		[DataRow("ex_2013", true, DisplayName = "Underscore kept for older selectors")]
		[DataRow("a", true, DisplayName = "One character")]
		[DataRow("", false, DisplayName = "Empty")]
		[DataRow("-s1", false, DisplayName = "Leading hyphen")]
		[DataRow("s1-", false, DisplayName = "Trailing hyphen")]
		[DataRow("s1.-2024", false, DisplayName = "Hyphen after a dot")]
		[DataRow("s1_2024-", false, DisplayName = "Trailing hyphen after underscore")]
		[DataRow("s1.2024.", false, DisplayName = "Trailing dot")]
		[DataRow(".s1", false, DisplayName = "Leading dot")]
		[DataRow("s1..2024", false, DisplayName = "Empty label")]
		[DataRow("s1 2024", false, DisplayName = "Space")]
		[DataRow("selector!", false, DisplayName = "Punctuation")]
		public void IsValid_FollowsLdhLabels(string selector, bool expected)
		{
			Assert.AreEqual(expected, SelectorName.IsValid(selector));
		}

		[TestMethod]
		public void IsValid_LabelLongerThan63_IsRejected()
		{
			Assert.IsFalse(SelectorName.IsValid(new string('a', 64)));
			Assert.IsTrue(SelectorName.IsValid(new string('a', 63)));
		}
	}
}
