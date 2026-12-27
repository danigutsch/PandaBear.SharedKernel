using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation;

/// <summary>Keeps files private with Windows access control lists. <see cref="EngineAccessList"/> decides which lists are private.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsEngineFileAccess : EngineFileAccess
{
    private readonly SecurityIdentifier _account = WindowsAccess.CurrentAccount();

    /// <inheritdoc />
    public override bool CheckAncestor(string path, bool isEnclosed)
    {
        WindowsAccess.RequireTrustedDirectory(path, _account.Value);
        return false;
    }

    /// <inheritdoc />
    public override void CreateDirectory(string path)
    {
        new DirectoryInfo(path).Create(Private(new DirectorySecurity(), InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit));
        DirectoryInfo directory = new(path);
        if (!directory.Exists || !WindowsAccess.Describe(directory.GetAccessControl(), directory.Attributes).IsPrivateTo(_account.Value, isDirectory: true))
        {
            throw NotPrivate(path);
        }
    }

    /// <inheritdoc />
    public override FileStream OpenPrivate(string path, FileMode mode)
    {
        FileInfo file = new(path);
        return Checked(file, file.Create(mode, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, Private(new FileSecurity(), InheritanceFlags.None)));
    }

    /// <summary>
    /// Checks the rights of the opened file. Whether the name is a link is read from the path, not from the handle, so it can change between the
    /// two. Only the account and administrators can do that, because the directory is private to the account.
    /// </summary>
    private FileStream Checked(FileInfo file, FileStream stream)
    {
        try
        {
            return WindowsAccess.Describe(stream.GetAccessControl(), file.Attributes).IsPrivateTo(_account.Value, isDirectory: false) ? stream : throw NotPrivate(file.FullName);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private T Private<T>(T security, InheritanceFlags inheritance)
        where T : FileSystemSecurity
    {
        security.SetOwner(_account);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(_account, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }
}
