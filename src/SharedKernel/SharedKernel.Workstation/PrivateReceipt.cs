using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// What the last delivery wrote: the revision that the caller gave, a digest of the declaration, and the identity of each file. It has no
/// value, no digest of one, and no length, so it cannot help to guess a short secret.
/// </summary>
/// <param name="Version">The version of the format.</param>
/// <param name="Revision">The revision of the encrypted document.</param>
/// <param name="Declaration">The digest of the declaration, which is public.</param>
/// <param name="Files">The inode and the time of the last write of each target, by its path.</param>
internal sealed record PrivateReceipt(int Version, string Revision, string Declaration, IReadOnlyDictionary<string, string> Files)
{
    /// <summary>Describes the files as they are now.</summary>
    /// <returns>The receipt, or <see langword="null"/> when a file is missing or is not private to its owner.</returns>
    public static PrivateReceipt? Of(PrivateFilesDeclaration declaration, string home, string revision)
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (var target in declaration.Targets)
        {
            if (Identity(new HomeDescent(home, RepositoryPath.Parse(target), AllowsGroupWrite: false)) is not { } identity)
            {
                return null;
            }

            files[target] = identity;
        }

        return new PrivateReceipt(1, revision, Digest(declaration), files);
    }

    /// <summary>Returns the receipt as the content of its file.</summary>
    public byte[] ToBytes() => [.. JsonSerializer.SerializeToUtf8Bytes(this, WorkstationJsonContext.Default.PrivateReceipt), .. "\n"u8];

    private static string? Identity(HomeDescent descent)
    {
        using var location = HomeLocation.Find(descent);
        if (location is null)
        {
            return null;
        }

        FileInfo file = new(location.Path);
        if (!file.Exists || file.LinkTarget is not null)
        {
            return null;
        }

        var written = FormattableString.Invariant($"{file.LastWriteTimeUtc.Ticks:x}");
        if (OperatingSystem.IsWindows())
        {
            return written;
        }

        var status = UnixFileStatus.ReadPath(location.Path);
        return status is { IsOwnedByCurrentUser: true, Mode: HomeFileModes.OwnerOnly } ? FormattableString.Invariant($"{status.Inode:x}.{written}") : null;
    }

    private static string Digest(PrivateFilesDeclaration declaration) => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(declaration, WorkstationJsonContext.Default.PrivateFilesDeclaration))));
}
