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
    /// <exception cref="InvalidOperationException">The handle is a file instead of a directory, or the reverse.</exception>
    public static AccessList Read(SafeFileHandle handle, bool isDirectory)
    {
        var attributes = File.GetAttributes(handle);
        if (attributes.HasFlag(FileAttributes.Directory) != isDirectory)
        {
            throw new InvalidOperationException("A file is in the place of a directory, or a directory in the place of a file.");
        }

        HandleSecurity security = new(handle, isDirectory);
        return new AccessList(
            security.GetOwner(typeof(SecurityIdentifier))?.Value,
            security.AreAccessRulesProtected,
            [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<AccessRule<FileSystemRights>>().Select(Read)],
            attributes.HasFlag(FileAttributes.ReparsePoint));
    }

    /// <summary>Gives full access to the administrators and the system, and to the other accounts of the host read access or none.</summary>
    public static T Protect<T>(T security, InheritanceFlags inheritance, bool isPrivate)
        where T : FileSystemSecurity
    {
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        List<(WellKnownSidType Kind, FileSystemRights Rights)> entries =
        [
            (WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl),
            (WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl),
        ];
        if (!isPrivate)
        {
            entries.Add((WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute));
        }

        foreach (var (kind, rights) in entries)
        {
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(kind, null), rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
        }

        return security;
    }

    /// <summary>Gives full access to one account, which also owns the object, and no access to anyone else.</summary>
    public static T ProtectFor<T>(T security, InheritanceFlags inheritance, SecurityIdentifier account)
        where T : FileSystemSecurity
    {
        security.SetOwner(account);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    private static AccessRule Read(AccessRule<FileSystemRights> rule) => new(
        rule.IdentityReference.Value,
        (int)rule.Rights,
        rule.AccessControlType == AccessControlType.Allow,
        rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly));
}
