using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The place of a file below the home directory, whose directories were checked. On Linux they stay open, so the place is the same one until
/// disposal whatever another process does to the names. Elsewhere it is a checked path.
/// </summary>
/// <param name="path">The path that reaches the file.</param>
/// <param name="held">What stays open, in the order in which it closes.</param>
internal sealed class HomeLocation(string path, params IDisposable[] held) : IDisposable
{
    /// <summary>Gets the path that reaches the file.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the open directory of the file, or <see langword="null"/> on a system that does not hold it open.</summary>
    [SupportedOSPlatform("linux")]
    public LinuxHeldDirectory? Directory => held.FirstOrDefault() as LinuxHeldDirectory;

    /// <summary>Finds the place without changing anything.</summary>
    /// <returns>The place, or <see langword="null"/> when a directory on the way does not exist.</returns>
    /// <exception cref="IOException">A directory on the way is a symbolic link or a file, or cannot be read.</exception>
    /// <exception cref="InvalidOperationException">Another account can change a directory on the way.</exception>
    public static HomeLocation? Find(HomeDescent descent) =>
        OperatingSystem.IsLinux() ? LinuxHomeDescent.Find(descent) : PathHomeDescent.Find(descent);

    /// <summary>Creates the directories that are missing, with owner-only permissions, and on Linux takes the lock of the home directory.</summary>
    /// <exception cref="IOException">Another command has the lock, or a directory on the way cannot be used.</exception>
    /// <exception cref="InvalidOperationException">Another account can change a directory on the way.</exception>
    public static HomeLocation Create(HomeDescent descent) =>
        OperatingSystem.IsLinux() ? LinuxHomeDescent.Create(descent) : PathHomeDescent.Create(descent);

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var item in held)
        {
            item.Dispose();
        }
    }
}
