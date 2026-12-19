using Microsoft.Exchange.Data.Mime;
using Microsoft.Exchange.Data.Transport.Email;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Exchange.DkimSigner.Helper
{
	/// <summary>
	/// Tells whether Exchange regards the sender of a message as internal.
	/// </summary>
	public static class SenderTrust
	{
		/// <summary>
		/// Set by Exchange to Anonymous, Internal, External or Partner. Exchange removes this header from mail that
		/// arrives from untrusted sources, so a sender on the internet can't set it.
		/// </summary>
		public const string AuthAsHeader = "X-MS-Exchange-Organization-AuthAs";

		/// <summary>
		/// Get the authentication source of a message.
		/// </summary>
		/// <returns>The header's value, several values separated by commas, or an empty string if there is none</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Unreadable means not trusted")]
		public static string GetAuthAs(EmailMessage message)
		{
			try
			{
				Header[] headers = message.RootPart.Headers.FindAll(AuthAsHeader);
				return string.Join(",", headers.Select(header => (header.Value ?? "").Trim()));
			}
			catch (Exception ex)
			{
				Logger.LogWarning("Couldn't read the header " + AuthAsHeader + ": " + ex.Message);
				return "";
			}
		}

		/// <summary>
		/// A missing header or more than one value is not trusted.
		/// </summary>
		public static bool IsInternal(string authAs)
		{
			return string.Equals(authAs, "Internal", StringComparison.OrdinalIgnoreCase);
		}
	}
}
