using System;
using System.IO;

namespace Configuration.DkimSigner
{
	/// <summary>
	/// Product names and default paths shared by the transport agent, the configuration library, and the PowerShell module.
	/// </summary>
	public static class Constants
	{
		/// <summary>
		/// Install folder name below Program Files, the transport agent identity, and the uninstall registry key.
		/// </summary>
		public const string DkimSignerAgentName = @"Exchange DkimSigner";

		/// <summary>
		/// Transport agent assembly file name.
		/// </summary>
		public const string DkimSignerAgentDll = @"ExchangeDkimSigner.dll";

		/// <summary>
		/// Application event log source.
		/// </summary>
		public const string DkimSignerEventlogSource = @"Exchange DKIM";

		/// <summary>
		/// Settings file in the install folder.
		/// </summary>
		public const string DkimSignerSettingsFile = @"settings.xml";

		/// <summary>
		/// Folder that holds the private keys.
		/// </summary>
		public const string DkimSignerKeysFolder = @"keys";

		/// <summary>
		/// Default install folder: Program Files\Exchange DkimSigner.
		/// </summary>
		public static string DkimSignerPath
		{
			get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\'), DkimSignerAgentName); }
		}

		/// <summary>
		/// Default keys folder below the install folder.
		/// </summary>
		public static string DkimSignerKeyPath
		{
			get { return Path.Combine(DkimSignerPath, DkimSignerKeysFolder); }
		}
	}
}
