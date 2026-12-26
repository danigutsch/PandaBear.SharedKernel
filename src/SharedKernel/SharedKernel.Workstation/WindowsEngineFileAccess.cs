using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Workstation;

/// <summary>Keeps an engine identity private with Windows access control lists. <see cref="EngineAccessList"/> decides which lists are private.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsEngineFileAccess : EngineFileAccess
{
    private readonly SecurityIdentifier _account = CurrentAccount();

    /// <inheritdoc />
    public override bool CheckAncestor(string path, bool isEnclosed)
    {
        DirectoryInfo directory = new(path);
        return Describe(directory.GetAccessControl(), directory.Attributes).IsTrustedAncestor(_account.Value)
            ? false
            : throw new InvalidOperationException($"{path} must be a directory that only the account, administrators, and the system can change.");
    }

    /// <inheritdoc />
    public override void CreateDirectory(string path)
    {
        new DirectoryInfo(path).Create(Private(new DirectorySecurity(), InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit));
        RequireDirectory(path);
    }

    /// <inheritdoc />
    public override void RequireDirectory(string path)
    {
        DirectoryInfo directory = new(path);
        if (!directory.Exists || !Describe(directory.GetAccessControl(), directory.Attributes).IsPrivateTo(_account.Value, isDirectory: true))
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

    /// <summary>Opens a file that others may read, but only the account, the administrators, and the system can change.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the file, or it is a link.</exception>
    public FileStream OpenTrusted(string path)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        try
        {
            return Describe(stream.GetAccessControl(), File.GetAttributes(path)).IsTrustedAncestor(_account.Value)
                ? stream
                : throw new InvalidOperationException($"{path} must be a file that only the account, administrators, and the system can change.");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    protected override FileStream OpenForReading(string path, bool isPublic) =>
        Checked(new FileInfo(path), new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 0));

    private static SecurityIdentifier CurrentAccount()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("Windows returned no identifier of the account.");
    }

    private static EngineAccessList Describe(FileSystemSecurity security, FileAttributes attributes) => new(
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

    /// <summary>
    /// Checks the rights of the opened file. Whether the name is a link is read from the path, not from the handle, so it can change between the
    /// two. Only the account and administrators can do that, because the directory is private to the account.
    /// </summary>
    private FileStream Checked(FileInfo file, FileStream stream)
    {
        try
        {
            return Describe(stream.GetAccessControl(), file.Attributes).IsPrivateTo(_account.Value, isDirectory: false) ? stream : throw NotPrivate(file.FullName);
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
