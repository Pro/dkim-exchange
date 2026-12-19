using System.Text.RegularExpressions;

namespace Configuration.DkimSigner
{
	/// <summary>
	/// Checks a DKIM selector. RFC 6376 defines the selector as a domain name, so each label is LDH:
	/// letters, digits and hyphens, 1 to 63 characters, and no hyphen at the start or end.
	/// Underscores stay allowed because earlier versions of this tool accepted them.
	/// </summary>
	public static class SelectorName
	{
		private static readonly Regex Pattern = new Regex(
			@"^[A-Za-z0-9_](?:[A-Za-z0-9_-]{0,61}[A-Za-z0-9_])?(?:\.[A-Za-z0-9_](?:[A-Za-z0-9_-]{0,61}[A-Za-z0-9_])?)*$",
			RegexOptions.CultureInvariant);

		/// <summary>
		/// True if <paramref name="selector"/> is a usable DKIM selector.
		/// </summary>
		public static bool IsValid(string selector)
		{
			return !string.IsNullOrEmpty(selector) && selector.Length <= 253 && Pattern.IsMatch(selector);
		}
	}
}
