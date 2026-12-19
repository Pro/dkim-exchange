# Transport agent internals

This page describes what `ExchangeDkimSigner.dll` does inside Exchange, what can go wrong for a message, and then walks through the same code in more detail.

## What the transport agent does

The transport agent is `ExchangeDkimSigner.dll`. Exchange loads it inside `MSExchangeTransport` and calls `DkimSigningRoutingAgentFactory`. At startup the factory reads `settings.xml` from the same folder as the DLL, loads the configured domain keys, and watches that file so later edits are picked up without restarting the service. A bad reload keeps the previous settings, and a settings or logging failure is written to the Application log instead of taking down transport.

For each message, Exchange raises `OnCategorizedMessage` after content conversion and before the delivery queue. The agent handles that event asynchronously, then signs if it can. It skips system messages and TNEF mail. The signing domain comes from the envelope sender (`MailItem.FromAddress`). If that address is empty, it falls back to `Message.Sender`. Domain matching is exact and case-insensitive, so a key for `example.com` does not sign `sub.example.com`.

If the domain is configured, the agent checks whether Exchange marked the sender as internal. By default it still signs mail that is not marked internal, which keeps printer and application relay mail signed, and it logs a throttled warning. With `RequireInternalSender` on, that mail goes out unsigned. Signing itself uses MimeKit: the message is rewritten once so Exchange formatting happens before the signature, then a DKIM-Signature header is added with the configured selector, algorithm, canonicalization, and headers. The `From` header is included in the signature even though the domain was chosen from the envelope sender.

If signing fails, the message is still delivered unsigned and the error is logged. The agent then resumes and completes the Exchange async context so the message can continue.

## Risk of losing a message

The signing path is built to keep mail moving. The agent never deletes, defers, or rejects a message. If it cannot sign, the usual result is that Exchange still delivers the message, without a DKIM signature, and the error goes to the Application log.

That is the intended failure mode for a missing key, a bad `settings.xml`, a TNEF or system message, an unconfigured domain, or an exception while signing. `HandleMessageEvent` catches those exceptions and, in `finally`, calls `Resume()` and `Complete()` so Exchange can continue with that message.

The remaining loss or stall risks are narrower:

* **The message can sit in categorization if `Complete()` never runs.** That happens if `GetAgentAsyncContext()` succeeds and then `ThreadPool.QueueUserWorkItem` fails before the worker starts. Once the worker is running, `Complete()` is in `finally`.
* **A crash of `MSExchangeTransport` during signing can delay the message.** Exchange normally retries queued mail after the service comes back. The integration test treats a lost or duplicated message as a failure, but that crash path is Exchange recovery, not an agent delete.
* **A failed rewrite can damage the message content.** Signing first copies the MIME into the mail item, then writes the signed copy. If the second write throws after the first rewrite, the agent still completes the event. The message is not dropped by this code, but the delivered copy could be the rewritten or incomplete content rather than the original.
* **A very large message is held in memory twice.** An out-of-memory failure can take down the transport process. Again, that is a service crash and retry, not a silent drop by the agent.

So the practical risk from this process is unsigned or delayed mail, and in a write or crash failure a damaged or retried message. The code does not intentionally lose mail.

## Deeper dive

Exchange registers the agent by factory type name and assembly path. The factory class is `Exchange.DkimSigner.DkimSigningRoutingAgentFactory`, which inherits `RoutingAgentFactory`. Exchange constructs that factory once for the transport process. The factory constructor creates one shared `DkimSigner`, loads settings, and starts the file watcher. Later, Exchange calls `CreateAgent` and receives a new `DkimSigningRoutingAgent` that holds a reference to that same signer.

```38:48:src/Exchange.DkimSigner/DkimSigningRoutingAgentFactory.cs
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
```

The agent does not look up an install path in the registry and does not assume `C:\Program Files\Exchange DkimSigner`. It takes the directory of the loaded DLL and reads `settings.xml` from that directory. Relative private-key paths are resolved as `<dll directory>\keys\<PrivateKeyFile>`. An absolute `PrivateKeyFile` is used as written. Network Service, the account that runs transport, must be able to read the DLL, `settings.xml`, and the key files.

```103:108:src/Exchange.DkimSigner/DkimSigningRoutingAgentFactory.cs
			string assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
			if (assemblyDir != null && config.Load(Path.Combine(assemblyDir, "settings.xml")))
			{
				dkimSigner.UpdateSettings(config);
				Logger.LogLevel = config.Loglevel;
				Logger.LogInformation("Exchange DKIM settings loaded: " + config.SigningAlgorithm + ", Canonicalization Header Algorithm: " + config.HeaderCanonicalization + ", Canonicalization Body Algorithm: " + config.BodyCanonicalization + ", Number of domains: " + dkimSigner.GetDomains().Count);
```

Settings load is retried because the configuration writer replaces `settings.xml` in one step, and a watcher event can arrive while the file is still locked or only partly written. `TryLoadSettings` tries five times, 200 ms apart. If every attempt fails, it logs the error and returns. It does not throw. An exception on the watcher thread would end the transport process, and an exception in the factory constructor would stop the agent from loading.

```71:86:src/Exchange.DkimSigner/DkimSigningRoutingAgentFactory.cs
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
```

The watcher listens for changes, creates, and renames of `settings.xml` in the DLL directory. One save can raise several events on different threads, so reloads take `loadMutex` and run one at a time. After a successful load, the Application log gets an information event with the algorithm, both canonicalization modes, and the number of domains.

`UpdateSettings` builds a new domain map instead of editing the live one. For each configured domain it resolves the key path, checks that the file exists, parses the PEM with `KeyHelper`, and creates a MimeKit `DkimSigner` with the domain, selector, algorithm, and canonicalization. A missing or unreadable key skips only that domain. A duplicate domain keeps the first entry. RSA keys shorter than 2048 bits and `RsaSha1` are accepted and logged as warnings.

If `settings.xml` lists one or more domains and none of their keys can be loaded, `UpdateSettings` throws and leaves the previous map in place. That keeps a bad key folder or a permissions mistake from turning a working signer into an agent that signs nothing. An empty domain list is allowed and clears signing. Header names are matched to MimeKit `HeaderId` values after hyphens are removed, so `Message-ID` becomes `MessageId`. Unknown names are ignored. `From` is always added, because DKIM requires it.

```140:145:src/Exchange.DkimSigner/DkimSigner.cs
				// A reload that cannot load any configured key must not replace working domains with an empty map.
				if (config.Domains.Count > 0 && newDomains.Count == 0)
				{
					Logger.LogError("None of the configured domain keys could be loaded. Keeping the previous settings.");
					throw new InvalidOperationException("None of the configured domain keys could be loaded.");
				}
```

`DkimSigner` also calls `CryptographyModule.Initialize()` in its constructor. Without that, MimeKit 5 treats S/MIME and PGP/MIME messages as ordinary multiparts, and a later rewrite can break those signatures. The domain dictionary uses ordinal ignore-case comparison, which is why `Example.COM` matches a key stored as `example.com`.

Each routing agent instance subscribes to `OnCategorizedMessage`. Exchange raises that event after content conversion, if conversion was needed, and before the message is placed in the delivery queue. That is late enough that later agents are the remaining risk to the signature, which is why this agent should run last. The handler does not sign on the Exchange callback thread. It takes an `AgentAsyncContext`, keeps it in a local variable, and queues the work on the thread pool. The context stays local because Exchange can reuse the agent object for the next message as soon as `Complete()` returns.

```59:62:src/Exchange.DkimSigner/DkimSigningRoutingAgent.cs
			AgentAsyncContext agentAsyncContext = GetAgentAsyncContext();
			MailItem mailItem = e.MailItem;

			ThreadPool.QueueUserWorkItem(state => HandleMessageEvent(mailItem, agentAsyncContext));
```

The worker calls `SignMailItem`. Any exception is logged. The `finally` block then calls `Resume()` on that same worker thread and immediately afterwards `Complete()`. Exchange requires `Complete()` before it continues with the message. `Resume()` immediately before `Complete()` avoids Application Event 1057. Logging itself never throws: a failed event-log write falls back to `Trace`.

```67:90:src/Exchange.DkimSigner/DkimSigningRoutingAgent.cs
		private void HandleMessageEvent(MailItem mailItem, AgentAsyncContext agentAsyncContext)
		{
			try
			{
				SignMailItem(mailItem);
			}
			catch (Exception ex)
			{
				Logger.LogError("Signing a mail item according to DKIM failed with an exception. Check the logged exception for details.\n" + ex);
			}
			finally
			{
				// Resume on this thread right before Complete(). Calling Resume earlier,
				// or only Complete(), leaves Event 1057 in the Application log.
				try
				{
					agentAsyncContext.Resume();
				}
				catch (Exception ex)
				{
					Logger.LogError("Could not resume the agent async context.\n" + ex);
				}

				agentAsyncContext.Complete();
			}
		}
```

`SignMailItem` first refuses system messages and messages that have a TNEF part. System messages are read-only at this event. TNEF is the Outlook and Exchange proprietary format, and a DKIM signature over that form would not survive normal MIME delivery. Those messages continue unsigned.

The signing domain is the domain of `MailItem.FromAddress`, which is the envelope sender from the SMTP `MAIL FROM` command. If that address is missing or invalid, the agent tries `Message.Sender`. If neither yields a domain, it logs a warning and leaves the message unsigned. The `From` header is still included in the signed header list. When the envelope domain and the `From` header domain differ, the signature uses `d=` of the envelope domain.

```109:136:src/Exchange.DkimSigner/DkimSigningRoutingAgent.cs
				// Sign for the envelope sender (MAIL FROM). That is the identity Exchange is routing.
				// The From header is still signed; see docs/Configuration.md.
				if (!mailItem.FromAddress.IsValid || mailItem.FromAddress.DomainPart == null)
				{
					// The FromAddress is empty. Try to get the domain from somewhere else (see https://github.com/Pro/dkim-exchange/issues/99)
					string smtpAddress = (mailItem.Message != null && mailItem.Message.Sender != null) ? mailItem.Message.Sender.SmtpAddress : null;
					if (!string.IsNullOrEmpty(smtpAddress))
					{
						try
						{
							domainPart = new MailAddress(smtpAddress).Host;
						}
						catch (FormatException)
						{
							// Ignore
						}
					}
					if (domainPart == null)
					{
						Logger.LogWarning("Invalid from address '" + mailItem.FromAddress + "' and invalid SmtpAddress '" + smtpAddress + "'. Not signing email.");
						return;
					}
				}
				else
				{
					// from address is valid
					domainPart = mailItem.FromAddress.DomainPart;
				}
```

The agent then looks up that domain in the current map. There is no parent-domain fallback. If the domain is present, `MaySign` decides whether the message may be signed. Internal senders are always allowed. A sender is internal only when `X-MS-Exchange-Organization-AuthAs` is exactly `Internal`. Exchange sets that header and strips it from mail that arrives from untrusted sources. A missing header, or more than one value, is treated as not internal.

When the sender is not internal, the default `RequireInternalSender = false` still signs the message and logs a warning at most once per hour and domain. That default keeps mail from printers and applications on anonymous relay connectors signed, because Exchange marks those senders `Anonymous`. The same default also means spoofed mail that arrives from the internet with a sender in a configured domain can be signed. With `RequireInternalSender` set to true, that mail is left unsigned and a warning is logged.

```186:191:src/Exchange.DkimSigner/DkimSigner.cs
			if (SenderTrust.IsInternal(authAs))
			{
				return true;
			}

			bool sign = !RequireInternalSender;
```

`SignMessage` writes the message in three stages. First it copies the current MIME into a memory stream and writes that copy back through `GetMimeWriteStream()`. Exchange can reformat a message when that write stream is used, and a signature made before that reformatting would fail verification. The second stage re-reads the reformatted message with MimeKit, using `MimeContentStorage.Source` so the original content of S/MIME and PGP/MIME parts is preserved. Under `settingsMutex`, MimeKit adds the DKIM-Signature header for the configured headers that are present on the message.

The third stage writes the signed message back to the mail item. MimeKit may flush the output stream before the whole message has been written, and the Exchange write stream throws if `Write` is called after `Flush`. The signed bytes are therefore buffered in a memory stream and then copied to the mail item. After that, Exchange continues delivery with the updated message.

```218:229:src/Exchange.DkimSigner/DkimSigner.cs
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
```

The live domain map and header list are replaced as a whole under `settingsMutex`. A message that is already signing finishes with the signer it started with, or waits on that lock. `GetDomains` returns the current dictionary reference under the same lock. Callers treat that dictionary as read-only.

The Application log source is `Exchange DKIM`. `LogLevel` in `settings.xml` selects what is written: 0 writes nothing, 1 writes errors, 2 adds warnings, 3 adds information, and 4 adds debug lines prefixed with `DEBUG:`. The default is 3. Messages longer than 30,000 characters are truncated because the event log rejects longer entries.

Taken together, the factory owns settings, keys, and the watcher for the life of the transport process. Each message gets a short agent instance, an async handoff, a domain and sender decision, and either a DKIM signature or an unsigned pass-through. The process is written so that a signing or settings failure leaves Exchange running and the message moving.
