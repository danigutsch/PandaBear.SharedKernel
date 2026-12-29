using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Reads the accounts that a Windows access control list allows.</summary>
[SupportedOSPlatform("windows")]
internal static class SigningKeyAccessRules
{
    /// <summary>Gets the group of every account.</summary>
    public static SecurityIdentifier Everyone { get; } = new(WellKnownSidType.WorldSid, null);

    /// <summary>Returns the accounts with access besides the current one, the system, and the administrators.</summary>
    public static string[] OtherAccounts(FileSystemSecurity security)
    {
        using var identity = WindowsIdentity.GetCurrent();
        string[] trusted = [identity.User!.Value, "S-1-5-18", "S-1-5-32-544"];
        return [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Where(static rule => rule.AccessControlType == AccessControlType.Allow)
            .Select(static rule => rule.IdentityReference.Value).Except(trusted, StringComparer.Ordinal)];
    }
}
