using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DnsClient;

namespace Configuration.DkimSigner.FileIO
{
	/// <summary>
	/// Result of a DKIM DNS check. <see cref="RecordText"/> is shown in the existing DNS box.
	/// </summary>
	public sealed class DkimDnsCheckResult
	{
		/// <summary>
		/// Text for the existing DNS record box.
		/// </summary>
		public string RecordText { get; private set; }

		/// <summary>
		/// Comparison or lookup status. Empty when there is nothing to compare.
		/// </summary>
		public string StatusText { get; private set; }

		/// <summary>
		/// True when the status label should be shown.
		/// </summary>
		public bool StatusVisible { get; private set; }

		/// <summary>
		/// True when the DNS public key matches the suggested record.
		/// </summary>
		public bool KeyMatches { get; private set; }

		private DkimDnsCheckResult(string recordText, string statusText, bool statusVisible, bool keyMatches)
		{
			RecordText = recordText;
			StatusText = statusText;
			StatusVisible = statusVisible;
			KeyMatches = keyMatches;
		}

		internal static DkimDnsCheckResult NoRecord(string queryName)
		{
			return new DkimDnsCheckResult("No record found for " + queryName, string.Empty, false, false);
		}

		internal static DkimDnsCheckResult Compared(string recordText, string statusText, bool keyMatches)
		{
			return new DkimDnsCheckResult(recordText, statusText, true, keyMatches);
		}
	}

	/// <summary>
	/// Looks up a DKIM TXT record and compares its public key with the suggested record.
	/// </summary>
	public static class DkimDnsCheck
	{
		private static readonly Regex PublicKey = new Regex(@";\s*p=([^\s]+)", RegexOptions.CultureInvariant);
		private static readonly Regex DkimVersion = new Regex(@"(^|;)\s*v\s*=\s*DKIM1(\s*;|\s*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		private static readonly Regex PublicKeyTag = new Regex(@"(^|;)\s*p\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		/// <summary>
		/// DNS name of the DKIM record: selector._domainkey.domain
		/// </summary>
		public static string QueryName(string selector, string domain)
		{
			return selector + "._domainkey." + domain;
		}

		/// <summary>
		/// Join the character-strings of one TXT record. Separate TXT records stay separate.
		/// </summary>
		public static string JoinTxtParts(IEnumerable<string> parts)
		{
			if (parts == null)
			{
				return string.Empty;
			}

			return string.Concat(parts);
		}

		/// <summary>
		/// True when the TXT value looks like a DKIM key record.
		/// </summary>
		public static bool LooksLikeDkim(string record)
		{
			if (string.IsNullOrEmpty(record))
			{
				return false;
			}

			return DkimVersion.IsMatch(record) || PublicKeyTag.IsMatch(record);
		}

		/// <summary>
		/// Pick the first TXT value that looks like DKIM. Returns null when none do.
		/// </summary>
		public static string SelectDkimRecord(IEnumerable<string> txtRecords)
		{
			if (txtRecords == null)
			{
				return null;
			}

			return txtRecords.FirstOrDefault(LooksLikeDkim);
		}

		/// <summary>
		/// Compare TXT values with the suggested DKIM record. Does not query DNS.
		/// </summary>
		public static DkimDnsCheckResult Evaluate(string queryName, IEnumerable<string> txtRecords, string suggestedRecord)
		{
			List<string> records = txtRecords == null
				? new List<string>()
				: txtRecords.Where(record => !string.IsNullOrEmpty(record)).ToList();

			if (records.Count == 0)
			{
				return DkimDnsCheckResult.NoRecord(queryName);
			}

			string dkimRecord = SelectDkimRecord(records);
			string shown = dkimRecord ?? records[0];
			if (dkimRecord == null)
			{
				return DkimDnsCheckResult.Compared(shown, "Could not extract public key from DNS record.", false);
			}

			Match matchesDns = PublicKey.Match(dkimRecord);
			Match matchesSuggested = PublicKey.Match(suggestedRecord ?? string.Empty);
			if (!matchesDns.Success)
			{
				return DkimDnsCheckResult.Compared(shown, "Could not extract public key from DNS record.", false);
			}

			if (!matchesSuggested.Success)
			{
				return DkimDnsCheckResult.Compared(shown, "Could not extract public key from suggested DNS record.", false);
			}

			if (string.Compare(matchesDns.Groups[1].Value, matchesSuggested.Groups[1].Value, StringComparison.Ordinal) == 0)
			{
				return DkimDnsCheckResult.Compared(shown, "DNS record public key is correct", true);
			}

			return DkimDnsCheckResult.Compared(shown, "DNS record public key does not match", false);
		}

		/// <summary>
		/// Query DNS for the DKIM TXT record and compare it with the suggested record.
		/// DNS failures throw. A missing record is reported in the result.
		/// </summary>
		/// <param name="selector">DKIM selector</param>
		/// <param name="domain">Signing domain</param>
		/// <param name="suggestedRecord">Record generated from the private key</param>
		/// <param name="nameServers">DNS servers to query. An empty list uses the Windows DNS configuration.</param>
		public static async Task<DkimDnsCheckResult> CheckAsync(string selector, string domain, string suggestedRecord, IList<IPAddress> nameServers)
		{
			string queryName = QueryName(selector, domain);
			LookupClient client = CreateClient(nameServers);
			IDnsQueryResponse response = await client.QueryAsync(queryName, QueryType.TXT).ConfigureAwait(false);

			if (response.HasError)
			{
				if (response.Header.ResponseCode == DnsHeaderResponseCode.NotExistentDomain)
				{
					return DkimDnsCheckResult.NoRecord(queryName);
				}

				throw new InvalidOperationException(response.ErrorMessage);
			}

			List<string> txtRecords = response.Answers.TxtRecords()
				.Select(record => JoinTxtParts(record.Text))
				.ToList();
			return Evaluate(queryName, txtRecords, suggestedRecord);
		}

		private static LookupClient CreateClient(IList<IPAddress> nameServers)
		{
			LookupClientOptions options = nameServers == null || nameServers.Count == 0
				? new LookupClientOptions()
				: new LookupClientOptions(nameServers.ToArray());
			options.UseCache = false;
			options.UseTcpFallback = true;
			return new LookupClient(options);
		}
	}
}
