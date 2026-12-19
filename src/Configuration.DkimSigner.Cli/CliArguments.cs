using System;
using System.Collections.Generic;

namespace Configuration.DkimSigner.Cli
{
	/// <summary>
	/// Parsed command line: command, optional action, and --name value options.
	/// </summary>
	internal sealed class CliArguments
	{
		private readonly Dictionary<string, List<string>> options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// First positional word, or null when none was given.
		/// </summary>
		public string Command { get; private set; }

		/// <summary>
		/// Second positional word, or null when none was given.
		/// </summary>
		public string Action { get; private set; }

		/// <summary>
		/// Parse arguments. Options use --name value. A repeated option keeps every value.
		/// </summary>
		public static CliArguments Parse(string[] args)
		{
			CliArguments parsed = new CliArguments();
			if (args == null || args.Length == 0)
			{
				return parsed;
			}

			List<string> positional = new List<string>();
			for (int i = 0; i < args.Length; i++)
			{
				string arg = args[i];
				if (arg == "--help" || arg == "-h" || arg == "/?")
				{
					parsed.Command = "help";
					return parsed;
				}

				if (arg.StartsWith("--", StringComparison.Ordinal))
				{
					string name = arg.Substring(2);
					if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
					{
						throw new CliUsageException("Option --" + name + " needs a value.");
					}

					parsed.Add(name, args[++i]);
					continue;
				}

				positional.Add(arg);
			}

			if (positional.Count > 0)
			{
				parsed.Command = positional[0];
			}

			if (positional.Count > 1)
			{
				parsed.Action = positional[1];
			}

			if (positional.Count > 2)
			{
				throw new CliUsageException("Unexpected argument: " + positional[2]);
			}

			return parsed;
		}

		/// <summary>
		/// True when the option was given.
		/// </summary>
		public bool Has(string name)
		{
			return options.ContainsKey(name);
		}

		/// <summary>
		/// Last value of an option, or null when it was not given.
		/// </summary>
		public string Get(string name)
		{
			List<string> values;
			return options.TryGetValue(name, out values) ? values[values.Count - 1] : null;
		}

		/// <summary>
		/// Last value of an option, or the fallback when it was not given.
		/// </summary>
		public string Get(string name, string fallback)
		{
			string value = Get(name);
			return value ?? fallback;
		}

		/// <summary>
		/// Every value of a repeated option.
		/// </summary>
		public IList<string> GetAll(string name)
		{
			List<string> values;
			return options.TryGetValue(name, out values) ? values : new List<string>();
		}

		/// <summary>
		/// Required option value.
		/// </summary>
		public string Require(string name)
		{
			string value = Get(name);
			if (string.IsNullOrEmpty(value))
			{
				throw new CliUsageException("Missing --" + name + ".");
			}

			return value;
		}

		private void Add(string name, string value)
		{
			List<string> values;
			if (!options.TryGetValue(name, out values))
			{
				values = new List<string>();
				options[name] = values;
			}

			values.Add(value);
		}
	}

	/// <summary>
	/// The command line cannot be run as written.
	/// </summary>
	internal sealed class CliUsageException : Exception
	{
		/// <summary>
		/// Creates a usage error.
		/// </summary>
		public CliUsageException(string message)
			: base(message)
		{
		}
	}
}
