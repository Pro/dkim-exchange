using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Configuration.DkimSigner.FileIO
{
	/// <summary>
	/// The folder with the private keys. Below Program Files, every local user could read them by default.
	/// </summary>
	public static class KeyFolder
	{
		/// <summary>
		/// Create the folder if needed, and allow access only to administrators, the system and Network Service, the
		/// account that the Exchange transport service runs as. Permissions that were set explicitly on the folder
		/// are kept. A folder that no longer inherits permissions was set up by an administrator and isn't changed.
		/// </summary>
		public static void Protect(string path)
		{
			Directory.CreateDirectory(path);

			DirectorySecurity security = Directory.GetAccessControl(path, AccessControlSections.Access);
			if (security.AreAccessRulesProtected)
			{
				return;
			}

			// Read the list first. Afterwards this account may no longer have access.
			string[] files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);

			security.SetAccessRuleProtection(true, false);
			Allow(security, WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl);
			Allow(security, WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
			Allow(security, WellKnownSidType.NetworkServiceSid, FileSystemRights.ReadAndExecute);
			Directory.SetAccessControl(path, security);

			foreach (string file in files)
			{
				InheritPermissions(file);
			}
		}

		/// <summary>
		/// Give a file the permissions of its folder only. A file that is moved keeps those of its old folder.
		/// </summary>
		public static void InheritPermissions(string file)
		{
			FileSecurity security = new FileSecurity();
			security.SetAccessRuleProtection(false, false);
			File.SetAccessControl(file, security);
		}

		private static void Allow(DirectorySecurity security, WellKnownSidType account, FileSystemRights rights)
		{
			security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, null), rights,
				InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
		}
	}
}
