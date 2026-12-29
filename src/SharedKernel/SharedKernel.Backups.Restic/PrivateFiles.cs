using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Backups.Restic;

/// <summary>Writes the files of an account on the Windows host that runs it. It decides nothing; <see cref="WindowsCredentialFile"/> does.</summary>
/// <param name="account">The current account.</param>
[SupportedOSPlatform("windows")]
internal sealed class PrivateFiles(SecurityIdentifier account) : IPrivateFiles
{
    /// <inheritdoc />
    public void CreateDirectory(string path) => new DirectoryInfo(path).Create(
        WindowsAccess.ProtectFor(new DirectorySecurity(), InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, account));

    /// <inheritdoc />
    public IDisposable Lock(string path) => Open(path, FileMode.OpenOrCreate);

    /// <inheritdoc />
    public void Create(string path, ReadOnlySpan<byte> content)
    {
        var stream = Open(path, FileMode.CreateNew);
        try
        {
            using (stream)
            {
                // WHY: A file system without access rules, such as exFAT, ignores the requested ones without an error.
                if (!WindowsAccess.Read(stream.SafeFileHandle, isDirectory: false).IsPrivateTo(account.Value))
                {
                    throw new InvalidOperationException($"{path} cannot be kept from other accounts. Use a drive with access rules, such as NTFS.");
                }

                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    /// <inheritdoc />
    public void Replace(string source, string destination) => File.Move(source, destination, overwrite: true);

    /// <inheritdoc />
    public void Delete(string path) => File.Delete(path);

    private FileStream Open(string path, FileMode mode) => new FileInfo(path).Create(
        mode, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, WindowsAccess.ProtectFor(new FileSecurity(), InheritanceFlags.None, account));
}
