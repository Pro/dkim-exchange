using Exchange.DkimSigner.Configuration;
using Exchange.DkimSigner.Helper;
using Microsoft.Exchange.Data.Transport;
using Microsoft.Exchange.Data.Transport.Routing;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.Mail;
using System.Threading;

namespace Exchange.DkimSigner
{
	/// <summary>
	/// Signs outgoing MIME messages according to the DKIM protocol.
	/// </summary>
	public sealed class DkimSigningRoutingAgent : RoutingAgent
	{
		/// <summary>
		/// The object that knows how to sign messages.
		/// </summary>
		private readonly DkimSigner dkimSigner;

		/// <summary>
		/// Initializes a new instance of the <see cref="DkimSigningRoutingAgent"/> class.
		/// </summary>
		/// <param name="dkimSigner">The object that knows how to sign messages.</param>
		/// 
		public DkimSigningRoutingAgent(DkimSigner dkimSigner)
		{
			this.dkimSigner = dkimSigner;

			OnCategorizedMessage += WhenMessageCategorized;
		}

		/// <summary>
		/// Fired when Exchange has performed content conversion, if it was required.
		/// The OnCategorizedMessage event is the last event that fires before the server
		/// puts the message in the delivery queue. This means it's a good time to sign the
		/// message, because it's unlikely that anything else will diddle with the message
		/// and invalidate our signature. (Our transport agent will need to be the last to run,
		/// though.)
		/// </summary>
		/// <param name="source">The source.</param>
		/// <param name="e">The <see cref="Microsoft.Exchange.Data.Transport.Routing.QueuedMessageEventArgs"/> instance containing the event data.</param>
		private void WhenMessageCategorized(CategorizedMessageEventSource source, QueuedMessageEventArgs e)
		{
			if (Logger.IsDebugEnabled())
			{
				Logger.LogDebug("Got new message, checking if I can sign it...");
			}

			// get the async context. For an example see: http://www.getcodesamples.com/src/D062E1E9/2552BA7
			// The agent uses the agentAsyncContext object when the agent uses asynchronous execution.
			// The AgentAsyncContext.Complete() method must be invoked
			// before the server will continue processing a message.
			// Resume() must run on the worker thread immediately before Complete(),
			// otherwise Exchange logs Event 1057.
			// Keep the context local: Exchange can reuse this agent for the next message as soon as Complete()
			// has been called, so a field could already belong to another message.
			AgentAsyncContext agentAsyncContext = GetAgentAsyncContext();
			MailItem mailItem = e.MailItem;

			ThreadPool.QueueUserWorkItem(state => HandleMessageEvent(mailItem, agentAsyncContext));
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Log general exceptions")]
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


		/// <summary>
		/// Signs the given mail item, if possible, according to the DKIM standard.
		/// </summary>
		/// <param name="mailItem">The mail item that is to be signed, if possible.</param>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Log general exceptions")]
		private void SignMailItem(MailItem mailItem)
		{
			// If the mail item is a "system message" then it will be read-only here,
			// and we can't sign it. Additionally, if the message has a "TnefPart",
			// then it is in a proprietary format used by Outlook and Exchange Server,
			// which means we shouldn't bother signing it.
			if (!mailItem.Message.IsSystemMessage && mailItem.Message.TnefPart == null)
			{
				string domainPart = null;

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

				/* If domain was found in define domain configuration */
				if (dkimSigner.GetDomains().TryGetValue(domainPart, out DomainElementSigner domainSigner))
				{
					try
					{
						if (dkimSigner.MaySign(domainPart, SenderTrust.GetAuthAs(mailItem.Message), mailItem.Message.MessageId))
						{
							dkimSigner.SignMessage(domainSigner, mailItem);
						}
					}
					catch (Exception ex)
					{
						Logger.LogError("Could not sign message: " + ex.Message);
					}

				}
				else 
				{
					if (Logger.IsDebugEnabled())
					{
						Logger.LogDebug("No entry found in config for domain '" + domainPart + "'");
					}
				}
			}
			else if (Logger.IsDebugEnabled())
			{
				Logger.LogDebug("Message is a System message or of TNEF format. Not signing.");
			}
		}
	}
}