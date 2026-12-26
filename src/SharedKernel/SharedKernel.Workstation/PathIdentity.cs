using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Decides whether two absolute paths name one file.</summary>
internal static class PathIdentity
{
    /// <summary>
    /// Reports whether two paths name one file. When both files exist on Unix, the files decide and not how the paths are written, because
    /// a volume of macOS can tell apart the case of names or not.
    /// </summary>
    /// <param name="first">A path.</param>
    /// <param name="second">Another path.</param>
    /// <param name="ignoresCase">Whether the names of files that do not both exist are compared without their case.</param>
    public static bool AreSame(string first, string second, bool ignoresCase) =>
        (OperatingSystem.IsWindows() ? null : AreSameFile(first, second))
        ?? string.Equals(first, second, ignoresCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    [UnsupportedOSPlatform("windows")]
    private static bool? AreSameFile(string first, string second)
    {
        try
        {
            var one = UnixFileStatus.ReadPath(first);
            var other = UnixFileStatus.ReadPath(second);
            return one.Device == other.Device && one.Inode == other.Inode;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
