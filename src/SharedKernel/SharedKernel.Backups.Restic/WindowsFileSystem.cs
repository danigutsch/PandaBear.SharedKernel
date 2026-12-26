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
    public AccessList DirectoryAccess(string path)
    {
        using var handle = WindowsHandle.OpenDirectory(path);
        return WindowsAccess.Read(handle, isDirectory: true);
    }

    /// <inheritdoc />
    public void CreateDirectory(string path, bool isPrivate) => new DirectoryInfo(path).Create(
        WindowsAccess.Protect(new DirectorySecurity(), InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, isPrivate));

    /// <inheritdoc />
    public Stream? Open(string path, out AccessList? access)
    {
        access = null;
        if (!File.Exists(path))
        {
            return null;
        }

        var handle = WindowsHandle.OpenFile(path);
        try
        {
            access = WindowsAccess.Read(handle, isDirectory: false);
            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void Write(string path, ReadOnlySpan<byte> content)
    {
        FileInfo stage = new(WindowsPath.Join(WindowsPath.Directory(path), $".stage-{Guid.NewGuid():N}"));
        try
        {
            var security = WindowsAccess.Protect(new FileSecurity(), InheritanceFlags.None, isPrivate: false);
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
    public bool IsOnFixedDrive(string path) => new DriveInfo(path[..1]).DriveType == DriveType.Fixed;
}
