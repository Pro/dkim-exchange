using System;
using System.Collections.Generic;

namespace Exchange.DkimSigner.Helper
{
	/// <summary>
	/// Limits how often the same event is logged, so that a flood of mail can't flood the event log.
	/// </summary>
	public sealed class EventThrottle
	{
		private sealed class Entry
		{
			public DateTime LastLogged;
			public int Suppressed;
		}

		private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
		private readonly TimeSpan interval;
		private readonly Func<DateTime> utcNow;

		public EventThrottle(TimeSpan interval, Func<DateTime> utcNow = null)
		{
			this.interval = interval;
			this.utcNow = utcNow ?? (() => DateTime.UtcNow);
		}

		/// <summary>
		/// Count an event and decide whether to log it.
		/// </summary>
		/// <param name="key">Identifies the kind of event</param>
		/// <param name="suppressed">Number of events with this key that were not logged since the last logged one</param>
		/// <returns>true if the event should be logged now</returns>
		public bool ShouldLog(string key, out int suppressed)
		{
			lock (entries)
			{
				DateTime now = utcNow();
				if (entries.TryGetValue(key, out Entry entry) && now - entry.LastLogged < interval)
				{
					entry.Suppressed++;
					suppressed = 0;
					return false;
				}

				suppressed = entry?.Suppressed ?? 0;
				entries[key] = new Entry { LastLogged = now };
				return true;
			}
		}
	}
}
