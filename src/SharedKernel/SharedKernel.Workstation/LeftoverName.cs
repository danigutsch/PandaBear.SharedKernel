using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Finds the second name of a file that a crash left. A new file gets its final name before it loses its temporary one, so an interruption
/// between the two leaves both.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static partial class LeftoverName
{
    /// <summary>Returns the path of the leftover, or <see langword="null"/> when a second name is not one of this library.</summary>
    /// <param name="path">The final name.</param>
    /// <param name="status">The status of the file, which has two names.</param>
    /// <exception cref="IOException">The directory cannot be read.</exception>
    public static string? Find(string path, UnixFileStatus status)
    {
        var name = Path.GetFileName(path);
        return Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)!).FirstOrDefault(entry =>
            IsOwn(Path.GetFileName(entry), name) && InstalledFile.Status(entry) is { } other && other.Inode == status.Inode && other.Device == status.Device);
    }

    private static bool IsOwn(string entry, string name) =>
        (entry.StartsWith($".{name}.", StringComparison.Ordinal) && Temporary.IsMatch(entry[(name.Length + 2)..]))
        || (name.StartsWith(KeyExchangeRecord.Prefix, StringComparison.Ordinal) && Journal.IsMatch(entry));

    [GeneratedRegex(@"\A[0-9a-f]{32}\.tmp\z", RegexOptions.CultureInvariant)]
    private static partial Regex Temporary { get; }

    [GeneratedRegex(@"\A(prepare|proposal|previous|rollback)\.[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Journal { get; }
}
