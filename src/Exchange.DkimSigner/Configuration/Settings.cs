using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace Exchange.DkimSigner.Configuration
{
	public class Settings
	{
		public int Loglevel { get; set; }
		public DkimAlgorithmKind SigningAlgorithm { get; set; }
		public DkimCanonicalizationKind HeaderCanonicalization { get; set; }
		public DkimCanonicalizationKind BodyCanonicalization { get; set; }

		/// <summary>
		/// Sign a message only if Exchange marks its sender as internal. Off by default, because mail from
		/// anonymous relay connectors (printers, applications) is not marked as internal.
		/// </summary>
		public bool RequireInternalSender { get; set; }

		[XmlArray]
		public List<string> HeadersToSign { get; set; }

		[XmlArray]
		public List<DomainElement> Domains { get; set; }

		public Settings()
		{
			Loglevel = 3;

			SigningAlgorithm = DkimAlgorithmKind.RsaSha256;
			HeaderCanonicalization = DkimCanonicalizationKind.Simple;
			BodyCanonicalization = DkimCanonicalizationKind.Simple;

			// Don't change because of serializer problem
			//this.HeadersToSign = new List<string>(new string[] { "From", "Subject", "To", "Date", "MessageId" });
			HeadersToSign = new List<string>();

			Domains = new List<DomainElement>();
		}

		/// <summary>
		/// Init settings
		/// </summary>
		public void InitHeadersToSign()
		{
			HeadersToSign = new List<string>(new[] { "From", "Subject", "To", "Date", "MessageId" });
		}

		/// <summary>
		/// Load the config file into this instance
		/// </summary>
		/// <param name="filename">Xml file name</param>
		/// <returns>The true if successfully loaded. False otherwise</returns>
		public bool Load(string filename)
		{
			if (File.Exists(filename))
			{
				// FileShare.Delete allows Save() to replace the file while it is being read
				using (Stream stream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
				{
					XmlSerializer serializer = new XmlSerializer(typeof(Settings));

					if (!(serializer.Deserialize(stream) is Settings settings))
						return false;

					Loglevel = settings.Loglevel;
					SigningAlgorithm = settings.SigningAlgorithm;
					HeaderCanonicalization = settings.HeaderCanonicalization;
					BodyCanonicalization = settings.BodyCanonicalization;
					RequireInternalSender = settings.RequireInternalSender;
					HeadersToSign = settings.HeadersToSign;
					Domains = settings.Domains;

					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Saves to an xml file. The file is replaced in one step, so the agent never reads a partly written file.
		/// </summary>
		/// <param name="filename">File path of the new xml file</param>
		public bool Save(string filename)
		{
			string directory = Path.GetDirectoryName(filename);
			if (directory == null)
			{
				return false;
			}
			if (!Directory.Exists(directory))
			{
				Directory.CreateDirectory(directory);
			}

			string tempFile = filename + ".tmp";
			try
			{
				using (StreamWriter writer = new StreamWriter(tempFile))
				{
					XmlSerializer serializer = new XmlSerializer(GetType());
					serializer.Serialize(writer, this);
					writer.Flush();
				}

				if (File.Exists(filename))
				{
					// Keeps the permissions of the existing file
					File.Replace(tempFile, filename, null);
				}
				else
				{
					File.Move(tempFile, filename);
				}
			}
			finally
			{
				// Only still there if something failed
				File.Delete(tempFile);
			}
			return true;
		}
	}
}