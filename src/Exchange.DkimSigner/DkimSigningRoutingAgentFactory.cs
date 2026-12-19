using Configuration.DkimSigner;
using Exchange.DkimSigner.Configuration;
using Microsoft.Exchange.Data.Transport;
using Microsoft.Exchange.Data.Transport.Routing;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using System.Threading;

namespace Exchange.DkimSigner
{
	/// <summary>
	/// Creates new instances of the DkimSigningRoutingAgent.
	/// </summary>
	public sealed class DkimSigningRoutingAgentFactory : RoutingAgentFactory
	{
		/// <summary>
		/// The main DKIM Signer instance used for all emails
		/// </summary>
		private readonly DkimSigner dkimSigner;

		/// <summary>
		/// Watcher for changes on the settings file causing a reload of the settings when changed
		/// </summary>
		private FileSystemWatcher watcher;

		/// <summary>
		/// One save raises several change events, on different threads. Load the settings one at a time.
		/// </summary>
		private readonly object loadMutex = new object();

		private const int LoadAttempts = 5;
		private const int LoadRetryDelayMilliseconds = 200;

		/// <summary>
		/// Initializes a new instance of the <see cref="DkimSigningRoutingAgentFactory"/> class.
		/// </summary>
		public DkimSigningRoutingAgentFactory()
		{
			if (Logger.IsDebugEnabled())
			{
				Logger.LogDebug("Initializing DkimSigner Service");
			}

			dkimSigner = new DkimSigner();

			TryLoadSettings();
			WatchSettings();
		}

		/// <summary>
		/// When overridden in a derived class, the 
		/// <see cref="M:Microsoft.Exchange.Data.Transport.Routing.RoutingAgentFactory.CreateAgent(Microsoft.Exchange.Data.Transport.SmtpServer)"/> 
		/// method returns an instance of a routing agent.
		/// </summary>
		/// <param name="server">The server on which the routing agent will operate.</param>
		/// <returns>The <see cref="DkimSigningRoutingAgent"/> instance.</returns>
		public override RoutingAgent CreateAgent(SmtpServer server)
		{
			return new DkimSigningRoutingAgent(dkimSigner);
		}

		/// <summary>
		/// Load the settings and never throw: an unhandled exception on the watcher's thread would end the
		/// Exchange transport process, and one in the constructor would stop the agent from loading.
		/// If the settings can't be loaded, the previous ones stay in use.
		/// </summary>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Log general exceptions")]
		private void TryLoadSettings()
		{
			lock (loadMutex)
			{
				for (int attempt = 1; ; attempt++)
				{
					try
					{
						LoadSettings();
						return;
					}
					catch (Exception ex)
					{
						// The file may be locked or only partly written. Give the writer time to finish.
						if (attempt >= LoadAttempts)
						{
							Logger.LogError("Couldn't load the settings file. Keeping the previous settings.\n" + ex);
							return;
						}
					}

					Thread.Sleep(LoadRetryDelayMilliseconds);
				}
			}
		}

		/// <summary>
		/// Load the settings from the settings.xml file and apply the new settings to the dkimSigner instance.
		/// </summary>
		private void LoadSettings()
		{
			Settings config = new Settings();
			config.InitHeadersToSign();

			string assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
			if (assemblyDir != null && config.Load(Path.Combine(assemblyDir, Constants.DkimSignerSettingsFile)))
			{
				dkimSigner.UpdateSettings(config);
				Logger.LogLevel = config.Loglevel;
				Logger.LogInformation(Constants.DkimSignerEventlogSource + " settings loaded: " + config.SigningAlgorithm + ", Canonicalization Header Algorithm: " + config.HeaderCanonicalization + ", Canonicalization Body Algorithm: " + config.BodyCanonicalization + ", Number of domains: " + dkimSigner.GetDomains().Count);
			}
			else
			{
				Logger.LogError("Couldn't load the settings file.\n");
			}
		}

		/// <summary>
		/// Watch for changes in the settings.xml file and reload them if a change is detected
		/// </summary>
		public void WatchSettings()
		{
			string assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
			if (assemblyDir == null)
			{
				Logger.LogWarning("Could not get directory name from path: " + Assembly.GetExecutingAssembly().Location + "\nSettings watcher disabled.");
				return;
			}
			string filename = Path.Combine(assemblyDir, Constants.DkimSignerSettingsFile);

			// Create a new FileSystemWatcher and set its properties.
			watcher = new FileSystemWatcher
			{
				Path = Path.GetDirectoryName(filename),

				// Watch for changes in LastWrite time, and for files being created or renamed:
				// the configuration tool writes a new file and then replaces settings.xml with it.
				NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,

				// Only watch text files.
				Filter = Path.GetFileName(filename)
			};

			// Add event handlers.
			watcher.Changed += OnChanged;
			watcher.Created += OnChanged;
			watcher.Renamed += OnChanged;

			// Begin watching.
			watcher.EnableRaisingEvents = true;
		}

		/// <summary>
		/// Event handler for handling change detection of the file watcher for settings.xml.
		/// </summary>
		/// <param name="source"></param>
		/// <param name="e"></param>
		private void OnChanged(object source, FileSystemEventArgs e)
		{
			Logger.LogInformation("Detected settings file change. Reloading...");
			TryLoadSettings();
		}
	}
}