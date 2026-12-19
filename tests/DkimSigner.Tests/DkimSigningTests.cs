using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Exchange.DkimSigner.Helper;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.X509;

namespace DkimSigner.Tests
{
	/// <summary>
	/// Signs a message the same way the agent does (KeyHelper + MimeKit DkimSigner) and verifies the
	/// signature with MimeKit's DkimVerifier. Guards the MimeKit / BouncyCastle dependency chain.
	/// </summary>
	[TestClass]
	public class DkimSigningTests
	{
		private const string Domain = "example.com";
		private const string Selector = "test";

		/// <summary>Answers the DKIM key query with the public half of the test key.</summary>
		private sealed class TestKeyResolver : IDnsResolver
		{
			private readonly string record;

			public TestKeyResolver(AsymmetricKeyParameter publicKey)
			{
				byte[] der = SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(publicKey).GetDerEncoded();
				record = "v=DKIM1; k=rsa; p=" + Convert.ToBase64String(der);
			}

			public DnsTxtResponse QueryTxt(string domain, CancellationToken cancellationToken = default(CancellationToken))
			{
				return domain == Selector + "._domainkey." + Domain
					? new DnsTxtResponse(new[] { record })
					: new DnsTxtResponse(DnsQueryStatus.NonExistentDomain);
			}

			public Task<DnsTxtResponse> QueryTxtAsync(string domain, CancellationToken cancellationToken = default(CancellationToken))
				=> Task.FromResult(QueryTxt(domain, cancellationToken));
		}

		private static MimeMessage CreateMessage()
		{
			var message = new MimeMessage();
			message.From.Add(new MailboxAddress("Sender", "sender@" + Domain));
			message.To.Add(new MailboxAddress("Recipient", "recipient@example.org"));
			message.Subject = "DKIM test";
			message.Body = new TextPart("plain") { Text = "Hello,\r\n\r\nThis message is DKIM signed.\r\n" };
			return message;
		}

		private static MimeKit.Cryptography.DkimSigner CreateSigner(DkimCanonicalizationAlgorithm canonicalization)
		{
			var key = KeyHelper.ParsePrivateKey(KeyHelperTests.TestData("private.pem"));
			return new MimeKit.Cryptography.DkimSigner(key, Domain, Selector, DkimSignatureAlgorithm.RsaSha256)
			{
				BodyCanonicalizationAlgorithm = canonicalization,
				HeaderCanonicalizationAlgorithm = canonicalization
			};
		}

		private static DkimVerifier CreateVerifier() =>
			new DkimVerifier(new TestKeyResolver(KeyHelper.ParsePublicKey(KeyHelperTests.TestData("private.pem"))));

		[TestMethod]
		[DataRow(DkimCanonicalizationAlgorithm.Simple)]
		[DataRow(DkimCanonicalizationAlgorithm.Relaxed)]
		public void Sign_ThenVerify_Succeeds(DkimCanonicalizationAlgorithm canonicalization)
		{
			var message = CreateMessage();
			CreateSigner(canonicalization).Sign(message, new[] { HeaderId.From, HeaderId.To, HeaderId.Subject });

			int index = message.Headers.IndexOf(HeaderId.DkimSignature);
			Assert.IsTrue(index >= 0, "DKIM-Signature header was not added");
			StringAssert.Contains(message.Headers[index].Value, "d=" + Domain);
			StringAssert.Contains(message.Headers[index].Value, "s=" + Selector);
			var result = CreateVerifier().Verify(message, message.Headers[index]);
			Assert.AreEqual(DkimSignatureStatus.Pass, result.Status, result.Reason);
		}

		[TestMethod]
		public void Sign_ThenTamperBody_FailsVerification()
		{
			var message = CreateMessage();
			CreateSigner(DkimCanonicalizationAlgorithm.Relaxed).Sign(message, new[] { HeaderId.From, HeaderId.Subject });

			((TextPart)message.Body).Text = "Tampered body.\r\n";

			int index = message.Headers.IndexOf(HeaderId.DkimSignature);
			Assert.AreEqual(DkimSignatureStatus.Fail, CreateVerifier().Verify(message, message.Headers[index]).Status);
		}

		/// <summary>
		/// Signing must not alter the body of an S/MIME message, or its own signature would break.
		/// Loads, signs and writes the message the same way the agent does.
		/// </summary>
		[TestMethod]
		public void Sign_SmimeSignedMessage_KeepsBodyAndVerifies()
		{
			// The agent's constructor registers MimeKit's cryptography support.
			Assert.IsNotNull(new Exchange.DkimSigner.DkimSigner());

			const string body =
				"This is an S/MIME signed message\r\n\r\n" +
				"--sig\r\n" +
				"Content-Type:   text/plain;\r\n\tcharset=\"us-ascii\"\r\n" +
				"Content-Transfer-Encoding: 7bit\r\n\r\n" +
				"Signed text with trailing spaces   \r\n\r\n" +
				"--sig\r\n" +
				"Content-Type: application/pkcs7-signature; name=smime.p7s\r\n" +
				"Content-Transfer-Encoding: base64\r\n\r\n" +
				"AAECAwQFBgcICQ==\r\n" +
				"--sig--\r\n";
			const string headers =
				"From: Sender <sender@" + Domain + ">\r\n" +
				"To: recipient@example.org\r\n" +
				"Subject: S/MIME\r\n" +
				"MIME-Version: 1.0\r\n" +
				"Content-Type: multipart/signed; protocol=\"application/pkcs7-signature\"; micalg=sha-256; boundary=sig\r\n\r\n";

			using (var input = new MemoryStream(Encoding.ASCII.GetBytes(headers + body)))
			using (var output = new MemoryStream())
			{
				var message = MimeMessage.Load(input, MimeContentStorage.Source);
				Assert.IsInstanceOfType(message.Body, typeof(MultipartSigned));

				CreateSigner(DkimCanonicalizationAlgorithm.Simple).Sign(message, new[] { HeaderId.From, HeaderId.Subject });
				message.WriteTo(FormatOptions.Default, output);

				string written = Encoding.ASCII.GetString(output.ToArray());
				Assert.AreEqual(body, written.Substring(written.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4));

				output.Position = 0;
				var sent = MimeMessage.Load(output);
				var result = CreateVerifier().Verify(sent, sent.Headers[sent.Headers.IndexOf(HeaderId.DkimSignature)]);
				Assert.AreEqual(DkimSignatureStatus.Pass, result.Status, result.Reason);
			}
		}
	}
}
