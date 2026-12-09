namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Makes a file unreadable for the length of a test, and puts its permissions back.</summary>
internal sealed class UnreadableFile : IDisposable
{
    private readonly string path;
    private readonly UnixFileMode before;

    /// <summary>Removes every permission of the file.</summary>
    /// <param name="path">The file.</param>
    internal UnreadableFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        this.path = path;
        before = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, UnixFileMode.None);
    }

    /// <summary>Restores the permissions.</summary>
    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, before);
        }
    }
}
