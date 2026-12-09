using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A file or directory that its owner cannot open, opened again when it is disposed so that the temporary directory can be removed.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ClosedPath : IDisposable
{
    private readonly string path;
    private readonly UnixFileMode original;

    /// <summary>Removes every permission from an existing file or directory.</summary>
    /// <param name="path">The file or directory.</param>
    internal ClosedPath(string path)
    {
        this.path = path;
        original = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <summary>Gets a value indicating whether this process can list the directory anyway, as a process with extra privileges can.</summary>
    internal bool CanList
    {
        get
        {
            try
            {
                _ = Directory.GetFileSystemEntries(path);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>Gets a value indicating whether this process can read the file anyway.</summary>
    internal bool CanRead
    {
        get
        {
            try
            {
                using var stream = File.OpenRead(path);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose() => File.SetUnixFileMode(path, original);
}
