using Exchange.DkimSigner.Configuration;
using Exchange.DkimSigner.Helper;
using Microsoft.Exchange.Data.Transport;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Exchange.DkimSigner
{
	/// <summary>
	/// Signs MIME messages according to the DKIM standard.
	/// </summary>
	public class DkimSigner
	{

		/// <summary>
		/// The headers that should be a part of the DKIM signature, if present in the message.
		/// </summary>
		private HeaderId[] eligibleHeaders;

		/// <summary>
		/// Map the domain Host part to the corresponding domain settings object.
		/// Never modified after it has been assigned: UpdateSettings replaces it as a whole.
		/// </summary>
		private Dictionary<string, DomainElementSigner> domains;

		/// <summary>
		/// Object used as a mutex when settings are updated during execution
		/// </summary>
		private readonly object settingsMutex;

		/// <summary>
		/// Sign only messages whose sender Exchange marks as internal
		/// </summary>
		public bool RequireInternalSender { get; private set; }

		/// <summary>
		/// Limits warnings about senders that are not internal to one per domain and hour
		/// </summary>
		private readonly EventThrottle senderWarnings = new EventThrottle(TimeSpan.FromHours(1));

		/// <summary>
		/// Initializes a new instance of the <see cref="DkimSigner"/> class.
		/// </summary>
		public DkimSigner()
		{
			domains = new Dictionary<string, DomainElementSigner>(StringComparer.OrdinalIgnoreCase);
			settingsMutex = new object();

			// Without this, MimeKit 5 parses S/MIME and PGP/MIME messages as plain multiparts.
			CryptographyModule.Initialize();
		}

		/// <summary>
		/// Apply new settings. If this throws, the previous settings stay in use.
		/// </summary>
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Log general exceptions")]
		public void UpdateSettings(Settings config)
		{
			lock (settingsMutex)
			{
				// Load the list of domains
				var newDomains = new Dictionary<string, DomainElementSigner>(StringComparer.OrdinalIgnoreCase);

				DkimSignatureAlgorithm signatureAlgorithm;

				switch (config.SigningAlgorithm)
				{
					case DkimAlgorithmKind.RsaSha1:
						signatureAlgorithm = DkimSignatureAlgorithm.RsaSha1;
						Logger.LogWarning("The signing algorithm is RsaSha1, which is obsolete. Many recipients treat such mail as unsigned. Change it to RsaSha256.");
						break;
					case DkimAlgorithmKind.RsaSha256:
						signatureAlgorithm = DkimSignatureAlgorithm.RsaSha256;
						break;
					default:
						// ReSharper disable once NotResolvedInText
						throw new ArgumentOutOfRangeException("config.SigningAlgorithm");
				}

				DkimCanonicalizationAlgorithm bodyCanonicalization = config.BodyCanonicalization == DkimCanonicalizationKind.Relaxed ? DkimCanonicalizationAlgorithm.Relaxed : DkimCanonicalizationAlgorithm.Simple;
				DkimCanonicalizationAlgorithm headerCanonicalization = config.HeaderCanonicalization == DkimCanonicalizationKind.Relaxed ? DkimCanonicalizationAlgorithm.Relaxed : DkimCanonicalizationAlgorithm.Simple;

				foreach (DomainElement domainElement in config.Domains)
				{
					string privateKey = domainElement.PrivateKeyPathAbsolute(
						Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
					if (String.IsNullOrEmpty(privateKey) || !File.Exists(privateKey))
					{
						Logger.LogError("The private key for domain " + domainElement.Domain + " wasn't found: " + privateKey + ". Ignoring domain.");
						continue;
					}

					//check if the private key can be parsed
					try
					{
						KeyHelper.ParseKeyPair(privateKey);
					}
					catch (Exception ex)
					{
						Logger.LogError("Couldn't load private key for domain " + domainElement.Domain + ": " + ex.Message);
						continue;
					}

					MimeKit.Cryptography.DkimSigner signer;
					try
					{
						AsymmetricKeyParameter key = KeyHelper.ParsePrivateKey(privateKey);

						if (key is RsaKeyParameters rsaKey && rsaKey.Modulus.BitLength < 2048)
						{
							Logger.LogWarning("The key for domain " + domainElement.Domain + " has only " + rsaKey.Modulus.BitLength + " bits. Create a new key with at least 2048 bits.");
						}

						signer = new MimeKit.Cryptography.DkimSigner(key, domainElement.Domain, domainElement.Selector, signatureAlgorithm)
						{
							BodyCanonicalizationAlgorithm = bodyCanonicalization,
							HeaderCanonicalizationAlgorithm = headerCanonicalization
						};
					}
					catch (Exception ex)
					{
						Logger.LogError("Could not initialize MimeKit DkimSigner for domain " + domainElement.Domain + ": " + ex.Message);
						continue;
					}

					if (newDomains.ContainsKey(domainElement.Domain))
					{
						Logger.LogWarning("The domain " + domainElement.Domain + " is configured more than once. Using the first entry.");
						continue;
					}
					newDomains.Add(domainElement.Domain, new DomainElementSigner(signer));
				}

				// A reload that cannot load any configured key must not replace working domains with an empty map.
				if (config.Domains.Count > 0 && newDomains.Count == 0)
				{
					Logger.LogError("None of the configured domain keys could be loaded. Keeping the previous settings.");
					throw new InvalidOperationException("None of the configured domain keys could be loaded.");
				}

				List<HeaderId> headerList = new List<HeaderId>();
				foreach (string headerToSign in config.HeadersToSign)
				{
					// The names in HeaderId have no hyphens: "Message-ID" is HeaderId.MessageId
					if (!Enum.TryParse(headerToSign.Replace("-", ""), true, out HeaderId headerId) || (headerId == HeaderId.Unknown))
					{
						Logger.LogWarning("Invalid value for header to sign: '" + headerToSign + "'. This header will be ignored.");
						continue;
					}
					headerList.Add(headerId);
				}

				// The From header must always be signed according to the DKIM specification.
				if (!headerList.Contains(HeaderId.From))
				{
					headerList.Add(HeaderId.From);
				}
				eligibleHeaders = headerList.ToArray();
				RequireInternalSender = config.RequireInternalSender;
				domains = newDomains;
			}
		}

		public Dictionary<string, DomainElementSigner> GetDomains()
		{
			lock (settingsMutex)
			{
				return domains;
			}
		}

		/// <summary>
		/// Decide whether a message for a configured domain may be signed, and log a warning if its sender is not internal.
		/// </summary>
		/// <param name="domain">The configured domain</param>
		/// <param name="authAs">What Exchange says about the sender, see <see cref="SenderTrust.GetAuthAs"/></param>
		/// <param name="messageId">Message ID for the warning</param>
		public bool MaySign(string domain, string authAs, string messageId)
		{
			if (SenderTrust.IsInternal(authAs))
			{
				return true;
			}

			bool sign = !RequireInternalSender;
			if (senderWarnings.ShouldLog(domain + "|" + sign, out int suppressed))
			{
				Logger.LogWarning("A message for domain " + domain + (sign ? " was accepted for signing" : " was NOT signed, and goes out without a DKIM signature") +
					", but Exchange doesn't mark its sender as internal (" + SenderTrust.AuthAsHeader + ": " + (authAs.Length == 0 ? "missing" : authAs) + "). Message ID: " + messageId + "\n" +
					(sign
						? "It may be from a relay connector for printers or applications, or be spoofed mail from outside. To sign only mail from internal senders, set RequireInternalSender in the settings."
						: "If this is from a trusted relay, set its receive connector to Externally Secured, or turn off RequireInternalSender in the settings.") +
					"\nSimilar messages since the last warning: " + suppressed + ". This warning is logged at most once per hour and domain.");
			}
			return sign;
		}

		/// <summary>
		/// Signs the given mail item using the provided signer. The mailItem object will be updated so that it includes the signature.
		/// </summary>
		/// <param name="domainSigner">The domain and its signer</param>
		/// <param name="mailItem">The mail item to sign</param>
		/// <returns></returns>
		public void SignMessage(DomainElementSigner domainSigner, MailItem mailItem)
		{
			// MailItem.GetMimeWriteStream() internally uses
			// Microsoft.Exchange.Data.Mime.MimeDocument.GetLoadStream(), which may reformat the
			// message using different formatting than is originally read from
			// MailItem.GetMimeReadStream().  To prevent these formatting changes from invalidating
			// the DKIM signature, we must read then write then re-read the message to ensure that
			// any formatting changes are made before we sign the message.
			using (MemoryStream memStream = new MemoryStream())
			{
				using (Stream inputStream = mailItem.GetMimeReadStream())
				{
					inputStream.Seek(0, SeekOrigin.Begin);
					inputStream.CopyTo(memStream);
				}
				memStream.Seek(0, SeekOrigin.Begin);
				using (Stream outputStream = mailItem.GetMimeWriteStream())
				{
					memStream.WriteTo(outputStream);
				}
			}

			using (Stream inputStream = mailItem.GetMimeReadStream())
			{
				inputStream.Seek(0, SeekOrigin.Begin);
				if (Logger.IsDebugEnabled())
				{
					Logger.LogDebug("Parsing the MimeMessage");
				}

				MimeMessage message = MimeMessage.Load(inputStream, MimeContentStorage.Source);
				// 'inputStream' cannot be disposed until we are done with 'message'

				if (Logger.IsDebugEnabled())
				{
					Logger.LogDebug("Signing the message");
				}

				lock (settingsMutex)
				{
					domainSigner.Signer.Sign(message, eligibleHeaders);
				}
				var value = message.Headers[HeaderId.DkimSignature];
				
				if (Logger.IsDebugEnabled())
				{
					Logger.LogDebug("Got signing header: " + value);
				}

				// The Stream returned by mailItem.GetMimeWriteStream() will throw an exception if
				// Stream.Write() is called after Stream.Flush() has been called, but
				// MimeMessage.WriteTo(FormatOptions, Stream) may call Stream.Flush() before the full
				// message has been written.  To avoid exceptions we must buffer the message in a
				// MemoryStream.
				using (MemoryStream memStream = new MemoryStream())
				{
					message.WriteTo(FormatOptions.Default, memStream);
					memStream.Seek(0, SeekOrigin.Begin);
					using (Stream outputStream = mailItem.GetMimeWriteStream())
					{
						memStream.WriteTo(outputStream);
					}
				}
			}
		}
	}
}