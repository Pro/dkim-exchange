extern alias dkimcli;
using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using dkimcli::Configuration.DkimSigner.FileIO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DkimSigner.Tests
{
	[TestClass]
	public class KeyFolderTests
	{
		private static readonly SecurityIdentifier Users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
		private static readonly SecurityIdentifier Administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
		private static readonly SecurityIdentifier LocalSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
		private static readonly SecurityIdentifier NetworkService = new SecurityIdentifier(WellKnownSidType.NetworkServiceSid, null);
		private static readonly SecurityIdentifier CurrentUser = WindowsIdentity.GetCurrent().User;

		private string parent;
		private string keys;

		[TestInitialize]
		public void Initialize()
		{
			parent = Path.Combine(Path.GetTempPath(), "DkimSigner.Tests-" + Guid.NewGuid());
			keys = Path.Combine(parent, "keys");
			Directory.CreateDirectory(keys);

			// Like Program Files: all users can read, and everything below inherits that
			Grant(parent, Users, FileSystemRights.ReadAndExecute);
			// An explicit permission, as an administrator might add. It also lets the test clean up without elevation.
			Grant(keys, CurrentUser, FileSystemRights.FullControl);
		}

		[TestCleanup]
		public void Cleanup()
		{
			Directory.Delete(parent, true);
		}

		[TestMethod]
		public void Protect_ExistingKeys_RemovesUsersAndKeepsExplicitPermissions()
		{
			string key = Path.Combine(keys, "example.pem");
			string subfolderKey = Path.Combine(keys, "example.com", "example.pem");
			Directory.CreateDirectory(Path.GetDirectoryName(subfolderKey));
			File.WriteAllText(key, "test");
			File.WriteAllText(subfolderKey, "test");
			CollectionAssert.Contains(Accounts(key), Users, "The test needs a key that users can read");

			KeyFolder.Protect(keys);

			var expected = new[] { Administrators, LocalSystem, NetworkService, CurrentUser };
			CollectionAssert.AreEquivalent(expected, Accounts(keys));
			CollectionAssert.AreEquivalent(expected, Accounts(key));
			CollectionAssert.AreEquivalent(expected, Accounts(subfolderKey));
			Assert.AreEqual("test", File.ReadAllText(key));
		}

		[TestMethod]
		public void Protect_FolderWithOwnPermissions_IsNotChanged()
		{
			DirectorySecurity security = Directory.GetAccessControl(keys);
			security.SetAccessRuleProtection(true, false);
			Directory.SetAccessControl(keys, security);

			KeyFolder.Protect(keys);

			CollectionAssert.AreEquivalent(new[] { CurrentUser }, Accounts(keys));
		}

		[TestMethod]
		public void InheritPermissions_FileMovedIntoFolder_LosesOldPermissions()
		{
			KeyFolder.Protect(keys);
			string source = Path.Combine(parent, "moved.pem");
			string target = Path.Combine(keys, "moved.pem");
			File.WriteAllText(source, "test");
			Grant(source, Users, FileSystemRights.Read);
			File.Move(source, target);
			CollectionAssert.Contains(Accounts(target), Users, "The test needs a file that brings its permissions along");

			KeyFolder.InheritPermissions(target);

			CollectionAssert.AreEquivalent(Accounts(keys), Accounts(target));
		}

		private static void Grant(string path, SecurityIdentifier account, FileSystemRights rights)
		{
			if (Directory.Exists(path))
			{
				DirectorySecurity security = Directory.GetAccessControl(path);
				security.AddAccessRule(new FileSystemAccessRule(account, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
				Directory.SetAccessControl(path, security);
			}
			else
			{
				FileSecurity security = File.GetAccessControl(path);
				security.AddAccessRule(new FileSystemAccessRule(account, rights, AccessControlType.Allow));
				File.SetAccessControl(path, security);
			}
		}

		private static SecurityIdentifier[] Accounts(string path)
		{
			FileSystemSecurity security = Directory.Exists(path) ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
			return security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
				.Select(rule => (SecurityIdentifier)rule.IdentityReference).Distinct().ToArray();
		}
	}
}
