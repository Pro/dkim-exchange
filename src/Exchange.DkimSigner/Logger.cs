using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Configuration.DkimSigner;

namespace Exchange.DkimSigner
{
	public static class Logger
	{
		/// <summary>
		/// The log level defined.
		/// Set to initial default level to log all
		/// </summary>
		public static int LogLevel { get; set; } = 99;

		private static EventLog logger;

		private const int MaxMessageLength = 30000;

		public static void LogDebug(string message)
		{
			if (LogLevel >= 4)
			{
				LogEntry("DEBUG: " + message, 0, EventLogEntryType.Information);
			}
		}

		public static bool IsDebugEnabled()
		{
			return LogLevel >= 4;
		}

		public static void LogInformation(string message)
		{
			if (LogLevel >= 3)
			{
				LogEntry(message, 0, EventLogEntryType.Information);
			}
		}

		public static void LogWarning(string message)
		{
			if (LogLevel >= 2)
			{
				LogEntry(message, 0, EventLogEntryType.Warning);
			}
		}

		public static void LogError(string message)
		{
			if (LogLevel >= 1)
			{
				LogEntry(message, 0, EventLogEntryType.Error);
			}
		}

		/// <summary>
		/// Write to the event log and never throw. This is called from catch blocks on background threads, where
		/// an exception would end the Exchange transport process.
		/// </summary>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Logging must never throw")]
		private static void LogEntry(string message, int id, EventLogEntryType logType)
		{
			try
			{
				if (logger == null)
				{
					logger = new EventLog
					{
						Source = Constants.DkimSignerEventlogSource
					};
				}

				// The event log rejects longer messages
				if (message.Length > MaxMessageLength)
				{
					message = message.Substring(0, MaxMessageLength);
				}

				logger.WriteEntry(message, logType, id);
			}
			catch (Exception ex)
			{
				Trace.TraceError("Couldn't write to the event log: " + ex.Message + "\n" + message);
			}
		}
	}
}