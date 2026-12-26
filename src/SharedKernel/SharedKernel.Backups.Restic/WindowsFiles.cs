using System.Runtime.Versioning;
using System.Security.Principal;

namespace SharedKernel.Backups.Restic;

/// <summary>Creates the checked files of the Windows host that runs this process.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsFiles
{
    /// <summary>Returns the files, whose credentials must belong to an account.</summary>
    public static IWindowsFiles For(SecurityIdentifier account) => new ProtectedFiles(new WindowsFileSystem(), account.Value);
}
