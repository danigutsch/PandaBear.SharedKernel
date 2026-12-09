using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Takes the write permission off a directory on Unix and gives it back when disposed, so that a test can prove how a file that cannot be written is reported.</summary>
[UnsupportedOSPlatform("windows")]
internal sealed class ReadOnlyDirectory : IDisposable
{
    private readonly string path;

    /// <summary>Takes permissions off a directory.</summary>
    /// <param name="path">The directory.</param>
    /// <param name="mode">The permissions to leave, by default read and enter only.</param>
    internal ReadOnlyDirectory(string path, UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserExecute)
    {
        this.path = path;
        File.SetUnixFileMode(path, mode);
    }

    /// <summary>Restores the permissions.</summary>
    public void Dispose() => File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
