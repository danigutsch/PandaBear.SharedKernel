using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>
/// Removes the temporary key files of runs that stopped before they removed them. Such a file can be a second name of the key, and a key with two names is
/// refused.
/// </summary>
internal static class LeftoverKeys
{
    private static readonly TimeSpan Age = TimeSpan.FromMinutes(1);

    /// <summary>Removes the files that are older than a minute, so that a run that still creates its key keeps it.</summary>
    /// <exception cref="IOException">A file cannot be examined or removed.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static void Remove(string directory, string keyName)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var limit = TimeProvider.System.GetUtcNow() - Age;
        foreach (var path in Directory.EnumerateFiles(directory, $".{keyName}.*.tmp").Where(path => IsTemporary(Path.GetFileName(path), keyName)))
        {
            if (File.GetLastWriteTimeUtc(path) < limit && (OperatingSystem.IsWindows() || IsRemovable(path)))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>Reports whether <see cref="SecureFile"/> gives this name to a temporary file: a dot, the name, 32 hexadecimal digits, and <c>.tmp</c>.</summary>
    private static bool IsTemporary(string name, string keyName) =>
        Guid.TryParseExact(name.AsSpan((keyName.Length + 2)..^4), "N", out _);

    /// <summary>Decides from the status of a temporary file whether it is one that this account left. In a private directory only root can add another one.</summary>
    /// <param name="type">What the entry is.</param>
    /// <param name="isOwned">Whether it belongs to the running account.</param>
    internal static bool IsRemovable(UnixFileType type, bool isOwned) => type == UnixFileType.RegularFile && isOwned;

    [UnsupportedOSPlatform("windows")]
    private static bool IsRemovable(string path)
    {
        var status = UnixFileStatus.ReadPath(path);
        return IsRemovable(status.Type, status.IsOwnedByCurrentUser);
    }
}
