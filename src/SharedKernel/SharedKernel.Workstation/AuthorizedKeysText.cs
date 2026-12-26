using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// The content of <c>authorized_keys</c>. The managed entries follow a line with the marker, the device, and the SHA-256 of these entries, so
/// their end is known and a change by hand is noticed. Every other line belongs to the user.
/// </summary>
/// <param name="marker">The comment that starts the marker line.</param>
/// <param name="keys">The declared keys.</param>
internal sealed class AuthorizedKeysText(string marker, InboundKeys keys)
{
    /// <summary>The name of the file in <c>.ssh</c>.</summary>
    public const string FileName = "authorized_keys";

    // WHY: Latin-1 keeps every byte of the user's lines, whatever their encoding is.
    private static readonly Encoding Bytes = Encoding.Latin1;

    /// <summary>Returns the file with the declared entries in the place of the managed ones, or after the last line without managed ones.</summary>
    /// <param name="installed">The file, or <see langword="null"/> when it does not exist.</param>
    /// <returns>The content, and the number of other entries that it keeps.</returns>
    /// <exception cref="InvalidOperationException">The managed entries belong to another device, were changed by hand, or are there twice.</exception>
    public (ReadOnlyMemory<byte> Content, int Others) Merge(ReadOnlyMemory<byte>? installed)
    {
        var body = keys.AuthorizedKeys.Select(static key => Bytes.GetString(Encoding.UTF8.GetBytes(key))).ToArray();
        var text = Bytes.GetString((installed ?? ReadOnlyMemory<byte>.Empty).Span);
        var lines = text.Split('\n');
        if (lines[^1].Length == 0)
        {
            lines = lines[..^1];
        }

        var (start, end) = Managed(lines);
        HashSet<string> declared = new(body, StringComparer.Ordinal);
        string[] before = [.. lines[..start].Where(line => !declared.Contains(line))];
        string[] after = [.. lines[end..].Where(line => !declared.Contains(line))];
        string[] merged = [.. before, $"{marker} {keys.Device} {Digest(body)}", .. body, .. after];
        return (Bytes.GetBytes(string.Concat(merged.Select(static line => line + "\n"))), before.Concat(after).Count(IsEntry));
    }

    /// <summary>
    /// Reports whether a file has at least one entry whose key is well formed. A comment, or a file of another format, does not let anyone in.
    /// </summary>
    public static bool HasEntry(ReadOnlySpan<byte> content) => Bytes.GetString(content).Split('\n')
        .Where(IsEntry)
        .Select(static line => line.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
        .Any(static words => words.Zip(words.Skip(1)).Any(static pair => SshText.IsKey(pair.First, pair.Second)));

    /// <summary>Returns the lowercase hexadecimal SHA-256 of a content.</summary>
    public static string Digest(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string Digest(IEnumerable<string> body) => Digest(Bytes.GetBytes(string.Concat(body.Select(static line => line + "\n"))));

    private static bool IsEntry(string line) => line.TrimStart() is [not '#' and not '\r', ..];

    /// <summary>Returns the range of the marker line and its entries, or an empty range at the end.</summary>
    private (int Start, int End) Managed(string[] lines)
    {
        var start = Array.FindIndex(lines, IsMarker);
        if (start < 0)
        {
            return (lines.Length, lines.Length);
        }

        if (Array.FindIndex(lines, start + 1, IsMarker) >= 0)
        {
            throw new InvalidOperationException("The file has several marker lines. Remove the managed entries that do not belong there, and run the command again.");
        }

        var digest = lines[start][(marker.Length + 1)..].Split(' ') is [var device, { Length: 64 } hash]
            ? device == keys.Device
                ? hash
                : throw new InvalidOperationException("The managed entries are marked for another device. Check the selected device and home directory.")
            : string.Empty;

        // WHY: The digest is the only record of where the managed entries end, because the user can add lines right after them.
        using var body = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (var end = start + 1; end <= lines.Length; end++)
        {
            if (Convert.ToHexStringLower(body.GetCurrentHash()) == digest)
            {
                return (start, end);
            }

            if (end < lines.Length)
            {
                body.AppendData(Bytes.GetBytes(lines[end] + "\n"));
            }
        }

        throw new InvalidOperationException("The managed entries were changed by hand. Check them, remove the marker line and the entries that must not stay, and run the command again.");
    }

    private bool IsMarker(string line) => line.StartsWith(marker + " ", StringComparison.Ordinal);
}
