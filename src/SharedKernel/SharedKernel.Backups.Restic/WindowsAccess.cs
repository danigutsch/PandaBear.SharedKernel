using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads and creates the access rules of Windows files. <see cref="AccessList"/> decides which rules are trusted.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAccess
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>Returns the owner, the access rules, and the link attribute of an open file or directory.</summary>
    public static AccessList Read(SafeFileHandle handle, bool isDirectory)
    {
        HandleSecurity security = new(handle, isDirectory);
        return new AccessList(
            security.GetOwner(typeof(SecurityIdentifier))?.Value,
            security.AreAccessRulesProtected,
            [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<AccessRule<FileSystemRights>>().Select(Read)],
            File.GetAttributes(handle).HasFlag(FileAttributes.ReparsePoint));
    }

    /// <summary>Gives full access to the administrators and the system, and read access to the other accounts of the host.</summary>
    public static T Protect<T>(T security, InheritanceFlags inheritance)
        where T : FileSystemSecurity
    {
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var (kind, rights) in new[]
        {
            (WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl),
            (WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl),
            (WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute),
        })
        {
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(kind, null), rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
        }

        return security;
    }

    private static AccessRule Read(AccessRule<FileSystemRights> rule) => new(
        rule.IdentityReference.Value,
        (int)rule.Rights,
        rule.AccessControlType == AccessControlType.Allow,
        rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly));
}
