using System.Runtime.Versioning;
using System.Security.AccessControl;
using SharedKernel.Workstation;

namespace SharedKernel.GitHubApp;

/// <summary>
/// The Windows counterpart of the owner-only modes: no account besides the current one, the administrators, and the system
/// has access. <see cref="EngineAccessList"/> judges the access control lists.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsOwnerOnly
{
    /// <summary>What a refused object lets happen.</summary>
    public const string Refusal = "lets another account in; only your account, administrators, and the system may have access";

    /// <summary>Returns whether an existing directory is closed to other accounts.</summary>
    public static bool IsClosedDirectory(string path)
    {
        DirectoryInfo directory = new(path);
        return IsClosed(directory.GetAccessControl(), directory.Attributes);
    }

    /// <summary>Returns whether an existing file is closed to other accounts.</summary>
    public static bool IsClosedFile(string path)
    {
        FileInfo file = new(path);
        return IsClosed(file.GetAccessControl(), file.Attributes);
    }

    /// <summary>Returns whether the opened file is closed to other accounts.</summary>
    public static bool IsClosed(FileStream stream) => IsClosed(stream.GetAccessControl(), File.GetAttributes(stream.SafeFileHandle));

    /// <summary>Creates a directory that only the current account can enter, and whose new files take that list.</summary>
    public static void CreateDirectory(string path)
    {
        var account = WindowsAccess.CurrentAccount();
        DirectorySecurity security = new();
        security.SetOwner(account);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            account, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).Create(security);
    }

    private static bool IsClosed(FileSystemSecurity security, FileAttributes attributes) =>
        WindowsAccess.Describe(security, attributes).IsClosedToOthers(WindowsAccess.CurrentAccount().Value);
}
