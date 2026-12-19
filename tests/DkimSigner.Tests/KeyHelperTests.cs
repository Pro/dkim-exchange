using System;
using System.IO;
using Exchange.DkimSigner.Helper;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Org.BouncyCastle.Crypto.Parameters;

namespace DkimSigner.Tests
{
	[TestClass]
	public class KeyHelperTests
	{
		internal static string TestData(string fileName) =>
			Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestData", fileName);

		[TestMethod]
		public void ParseKeyPair_RsaPrivateKeyPem_ReturnsMatchingKeyPair()
		{
			var pair = KeyHelper.ParseKeyPair(TestData("private.pem"));

			Assert.IsTrue(pair.Private.IsPrivate);
			Assert.IsFalse(pair.Public.IsPrivate);
			var priv = (RsaPrivateCrtKeyParameters)pair.Private;
			var pub = (RsaKeyParameters)pair.Public;
			Assert.AreEqual(priv.Modulus, pub.Modulus);
			Assert.AreEqual(priv.PublicExponent, pub.Exponent);
		}

		[TestMethod]
		public void ParsePrivateKey_RsaPrivateKeyPem_ReturnsPrivateKey()
		{
			var key = KeyHelper.ParsePrivateKey(TestData("private.pem"));

			Assert.IsTrue(key.IsPrivate);
			Assert.IsInstanceOfType(key, typeof(RsaPrivateCrtKeyParameters));
		}

		[TestMethod]
		public void ParsePublicKey_RsaPrivateKeyPem_DerivesPublicKey()
		{
			var key = KeyHelper.ParsePublicKey(TestData("private.pem"));

			Assert.IsFalse(key.IsPrivate);
			Assert.AreEqual(1024, ((RsaKeyParameters)key).Modulus.BitLength);
		}

		[TestMethod]
		public void ParseKeyPair_DerFile_ThrowsFormatException()
		{
			Assert.ThrowsExactly<FormatException>(() => KeyHelper.ParseKeyPair(TestData("private.der")));
		}

		[TestMethod]
		public void ParseKeyPair_MissingFile_ThrowsFileNotFoundException()
		{
			Assert.ThrowsExactly<FileNotFoundException>(() => KeyHelper.ParseKeyPair(TestData("does-not-exist.pem")));
		}
	}
}
