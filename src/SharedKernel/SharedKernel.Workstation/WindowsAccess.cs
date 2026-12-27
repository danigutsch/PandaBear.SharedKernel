using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation;

/// <summary>Reads the access control lists of Windows, which <see cref="EngineAccessList"/> judges. SharedKernel.Packages and SharedKernel.Secrets compile this file too.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAccess
{
    /// <summary>Returns the security identifier of the running account.</summary>
    /// <exception cref="InvalidOperationException">Windows returned none.</exception>
    public static SecurityIdentifier CurrentAccount()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("Windows returned no identifier of the account.");
    }

    /// <summary>Describes the owner and the entries of an object.</summary>
    /// <param name="security">The access control list.</param>
    /// <param name="attributes">The attributes, which say whether the object is a link.</param>
    public static EngineAccessList Describe(FileSystemSecurity security, FileAttributes attributes) => new(
        security.GetOwner(typeof(SecurityIdentifier))?.Value,
        security.AreAccessRulesProtected,
        attributes.HasFlag(FileAttributes.ReparsePoint),
        [
            .. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(static rule => new EngineAccessRule(
                rule.IdentityReference.Value,
                unchecked((uint)rule.FileSystemRights),
                rule.AccessControlType == AccessControlType.Allow,
                rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly))),
        ]);

    /// <summary>Checks that only the account, the administrators, and the system can change a directory.</summary>
    /// <param name="path">The directory.</param>
    /// <param name="account">The security identifier of the account.</param>
    /// <exception cref="InvalidOperationException">Another account can change the directory, or it is a link.</exception>
    public static void RequireTrustedDirectory(string path, string account)
    {
        DirectoryInfo directory = new(path);
        if (!Describe(directory.GetAccessControl(), directory.Attributes).IsTrustedAncestor(account))
        {
            throw new InvalidOperationException($"{path} must be a directory that only the account, administrators, and the system can change.");
        }
    }
}
