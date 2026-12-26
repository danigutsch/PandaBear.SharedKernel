using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads and creates the access rules of Windows files. <see cref="AccessList"/> decides which rules are trusted.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAccess
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>Returns the owner and the access rules of a file or directory.</summary>
    public static AccessList Read(FileSystemSecurity security) => new(
        security.GetOwner(typeof(SecurityIdentifier))?.Value,
        security.AreAccessRulesProtected,
        [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(Read)]);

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

    private static AccessRule Read(FileSystemAccessRule rule) => new(
        rule.IdentityReference.Value,
        (int)rule.FileSystemRights,
        rule.AccessControlType == AccessControlType.Allow,
        rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly));
}
