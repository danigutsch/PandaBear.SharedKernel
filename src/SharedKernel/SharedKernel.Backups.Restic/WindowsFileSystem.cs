using System.Runtime.Versioning;
using System.Security.AccessControl;

namespace SharedKernel.Backups.Restic;

/// <summary>The file system of the Windows host that runs it. It decides nothing; <see cref="ProtectedFiles"/> does.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsFileSystem : IWindowsFileSystem
{
    /// <inheritdoc />
    public bool DirectoryExists(string path) => Directory.Exists(path);

    /// <inheritdoc />
    public AccessList DirectoryAccess(string path) => WindowsAccess.Read(new DirectoryInfo(path).GetAccessControl());

    /// <inheritdoc />
    public void CreateDirectory(string path)
    {
        DirectoryInfo directory = new(path);
        directory.Parent!.Create();
        directory.Create(WindowsAccess.Protect(new DirectorySecurity(), InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit));
    }

    /// <inheritdoc />
    public Stream? Open(string path, out AccessList? access)
    {
        access = null;
        if (!File.Exists(path))
        {
            return null;
        }

        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            access = WindowsAccess.Read(stream.GetAccessControl());
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void Write(string path, ReadOnlySpan<byte> content)
    {
        FileInfo stage = new(WindowsPath.Join(WindowsPath.Directory(path), $".stage-{Guid.NewGuid():N}"));
        try
        {
            var security = WindowsAccess.Protect(new FileSecurity(), InheritanceFlags.None);
            using (var stream = stage.Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, security))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            File.Move(stage.FullName, path, overwrite: true);
        }
        finally
        {
            File.Delete(stage.FullName);
        }
    }

    /// <inheritdoc />
    public bool IsOnLocalDrive(string path) => new DriveInfo(path[..1]).DriveType is DriveType.Fixed or DriveType.Removable;
}
