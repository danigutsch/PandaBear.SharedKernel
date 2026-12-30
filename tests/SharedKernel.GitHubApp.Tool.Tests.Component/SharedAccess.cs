using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Changes who can read a file, a directory, or its access control list.</summary>
[SupportedOSPlatform("windows")]
internal static class SharedAccess
{
    private static readonly FileSystemAccessRule Everyone = new(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Read, AccessControlType.Allow);

    /// <summary>Opens a directory.</summary>
    public static void Allow(DirectoryInfo directory)
    {
        var security = directory.GetAccessControl();
        security.AddAccessRule(Everyone);
        directory.SetAccessControl(security);
    }

    /// <summary>Keeps every account, the owner included, from reading the access control list of a directory.</summary>
    public static void HideList(DirectoryInfo directory)
    {
        // WHY: The owner can always read the list unless a rule for the owner rights says otherwise.
        SecurityIdentifier ownerRights = new("S-1-3-4");
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(ownerRights, FileSystemRights.ReadPermissions, AccessControlType.Deny));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.ReadPermissions, AccessControlType.Deny));
        directory.SetAccessControl(security);
    }

    /// <summary>Opens a file.</summary>
    public static void Allow(FileInfo file)
    {
        var security = file.GetAccessControl();
        security.AddAccessRule(Everyone);
        file.SetAccessControl(security);
    }
}
