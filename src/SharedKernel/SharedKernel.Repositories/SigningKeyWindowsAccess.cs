using System.Runtime.Versioning;
using System.Security.AccessControl;
using SharedKernel.Workstation;

namespace SharedKernel.Repositories;

/// <summary>What the files of a signing key require of their Windows access control lists. <see cref="EngineAccessList"/> judges them.</summary>
[SupportedOSPlatform("windows")]
internal static class SigningKeyWindowsAccess
{
    /// <summary>Creates a directory that only the current account can enter, and whose new files take that list.</summary>
    public static void CreatePrivateDirectory(string path)
    {
        var account = WindowsAccess.CurrentAccount();
        DirectorySecurity security = new();
        security.SetOwner(account);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(
            account, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).Create(security);
    }

    /// <summary>Requires that only the account, the administrators, and the system can change the directory of a key.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the directory, or it is a link.</exception>
    public static void RequireTrustedDirectory(string path) =>
        WindowsAccess.RequireTrustedDirectory(path, WindowsAccess.CurrentAccount().Value);

    /// <summary>Requires a regular file to which no other account has any access.</summary>
    /// <exception cref="InvalidOperationException">The file is a link, or another account owns it or has access to it.</exception>
    public static void RequirePrivateFile(string path)
    {
        FileInfo file = new(path);
        if (!WindowsAccess.Describe(file.GetAccessControl(), file.Attributes).IsClosedToOthers(WindowsAccess.CurrentAccount().Value))
        {
            throw new InvalidOperationException(
                "The private key exists, but it must belong to your account, must not be a link, and must give only your account, administrators, and the system access. Check who could read it before you use it.");
        }
    }
}
