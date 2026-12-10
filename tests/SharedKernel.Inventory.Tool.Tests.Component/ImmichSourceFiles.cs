using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes synthetic photographs and records everything about a tree so that a test can prove it was left alone.</summary>
internal static class ImmichSourceFiles
{
    /// <summary>Writes a file with the given bytes and a fixed old modification time, creating its directories.</summary>
    internal static string Write(string root, string relative, string content)
    {
        var path = Path.Join(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 5, 17, 8, 30, 0, DateTimeKind.Utc));
        return path;
    }

    /// <summary>Returns the SHA-1 checksum of a file as Immich writes it.</summary>
    internal static string Checksum(string path) => ImmichSha1.Of(File.ReadAllBytes(path));

    /// <summary>Returns the SHA-1 checksum of a text as Immich writes it.</summary>
    internal static string ChecksumOf(string content) => ImmichSha1.Of(Encoding.UTF8.GetBytes(content));

    /// <summary>Captures every file's relative path, bytes digest and last write time, and every directory's path.</summary>
    internal static SortedDictionary<string, string> Snapshot(string root)
        => new(Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories).ToDictionary(
            entry => Path.GetRelativePath(root, entry),
            entry => File.Exists(entry) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry))) + "@" + File.GetLastWriteTimeUtc(entry).Ticks : "directory",
            StringComparer.Ordinal), StringComparer.Ordinal);
}
