using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Lets every account read a file or a directory.</summary>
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

    /// <summary>Opens a file.</summary>
    public static void Allow(FileInfo file)
    {
        var security = file.GetAccessControl();
        security.AddAccessRule(Everyone);
        file.SetAccessControl(security);
    }
}
