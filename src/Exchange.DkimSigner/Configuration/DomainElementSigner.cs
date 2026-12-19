namespace Exchange.DkimSigner.Configuration
{
	public class DomainElementSigner
	{
		public MimeKit.Cryptography.DkimSigner Signer { get; set; }

		public DomainElementSigner(MimeKit.Cryptography.DkimSigner signerInstance)
		{
			Signer = signerInstance;
		}
	}
}
