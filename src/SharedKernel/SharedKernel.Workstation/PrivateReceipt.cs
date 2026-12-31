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
/// <param name="Files">
/// The identity of each target, by its path: the inode, the time of the last write, and the time of the last change. On Windows it is only the
/// time of the last write.
/// </param>
/// <param name="SigningKeys">
/// The path of the public signing key that the host chose, by the path of the target. A target whose signing key comes from the document is
/// not there.
/// </param>
internal sealed record PrivateReceipt(
    int Version, string Revision, string Declaration, IReadOnlyDictionary<string, string> Files, IReadOnlyDictionary<string, string> SigningKeys)
{
    /// <summary>Describes the files as they are now.</summary>
    /// <param name="declaration">The files.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="revision">The revision of the encrypted document.</param>
    /// <param name="keyed">The targets whose content has the signing key that the host chose.</param>
    /// <returns>The receipt, or <see langword="null"/> when a file is missing or is not private to its owner.</returns>
    public static PrivateReceipt? Of(PrivateFilesDeclaration declaration, string home, string revision, IEnumerable<string> keyed)
    {
        Dictionary<string, string> files = new(StringComparer.Ordinal);
        foreach (var target in declaration.Targets)
        {
            // WHY: A link in place of a file is a changed file, which the next delivery reports or replaces, and not a failure of this check.
            HomeDescent descent = new(home, RepositoryPath.Parse(target), AllowsGroupWrite: false) { IsLink = true };
            if (Identity(descent) is not { } identity)
            {
                return null;
            }

            files[target] = identity;
        }

        return new PrivateReceipt(1, revision, Digest(declaration), files, Keys(declaration, home, [.. keyed]));
    }

    /// <summary>
    /// Reports whether an installed receipt is the one of the files as they are now. The receipt itself tells which targets have a signing key
    /// of the host, because only the document can tell it otherwise.
    /// </summary>
    /// <param name="installed">The content of the installed receipt.</param>
    /// <param name="declaration">The files.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="revision">The revision of the encrypted document.</param>
    public static bool IsCurrent(ReadOnlySpan<byte> installed, PrivateFilesDeclaration declaration, string home, string revision)
    {
        try
        {
            return JsonSerializer.Deserialize(installed, WorkstationJsonContext.Default.PrivateReceipt) is { } receipt
                && installed.SequenceEqual(Of(declaration, home, revision, receipt.SigningKeys.Keys)?.ToBytes());
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Reports whether an installed receipt lists a file as it was read.</summary>
    /// <param name="installed">The content of the installed receipt.</param>
    /// <param name="target">The path of the file.</param>
    /// <param name="file">The file as it was read.</param>
    public static bool Lists(ReadOnlySpan<byte> installed, string target, InstalledFile file)
    {
        try
        {
            return JsonSerializer.Deserialize(installed, WorkstationJsonContext.Default.PrivateReceipt) is { Files: { } files }
                && files.TryGetValue(target, out var identity)
                && identity is not null
                && identity == file.Identity;
        }
        catch (JsonException)
        {
            return false;
        }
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

        if (OperatingSystem.IsWindows())
        {
            return InstalledFile.IdentityOf(file.LastWriteTimeUtc);
        }

        var status = UnixFileStatus.ReadPath(location.Path);
        return status is { IsOwnedByCurrentUser: true, Mode: HomeFileModes.OwnerOnly } ? InstalledFile.IdentityOf(file.LastWriteTimeUtc, status) : null;
    }

    private static Dictionary<string, string> Keys(PrivateFilesDeclaration declaration, string home, HashSet<string> keyed)
    {
        Dictionary<string, string> keys = new(StringComparer.Ordinal);
        foreach (var file in declaration.Files.Where(file => keyed.Contains(file.Target)))
        {
            if (GitDeclaration.SigningKey(file.SigningKeys, home) is { } key)
            {
                keys[file.Target] = key;
            }
        }

        return keys;
    }

    private static string Digest(PrivateFilesDeclaration declaration) => Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(declaration, WorkstationJsonContext.Default.PrivateFilesDeclaration))));
}
