using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the identity of an SSH public key line: its type and base64 body. The comment is not part of the identity.</summary>
internal static class ForgejoKeyMaterial
{
    private const int MaxLength = 4096;
    private const int MaxTitle = 128;

    /// <summary>Returns the type and base64 body, which identify the key. A comment never does.</summary>
    internal static string Blob(string key) => string.Join(' ', key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(2));

    /// <summary>Returns the account's key title: the first word of the comment, or <c>{login}-declared</c> when the line has none.</summary>
    internal static string Title(string login, string key) => key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: > 2 } parts ? parts[2] : $"{login}-declared";

    /// <summary>Returns the <c>SHA256:</c> fingerprint of the key body, or <c>unreadable</c> when the body is not base64.</summary>
    internal static string Fingerprint(string key)
    {
        var parts = key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var buffer = new byte[parts.Length > 1 ? parts[1].Length : 0];
        return parts.Length > 1 && Convert.TryFromBase64String(parts[1], buffer, out var written)
            ? "SHA256:" + Convert.ToBase64String(SHA256.HashData(buffer.AsSpan(0, written))).TrimEnd('=')
            : "unreadable";
    }

    /// <summary>Accepts one line holding a key type, a base64 body and an optional comment.</summary>
    /// <exception cref="FormatException">The line is not a public key: it is too long, has an option prefix, or its body is not base64.</exception>
    internal static string Validate(string key)
    {
        var parts = key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var buffer = new byte[parts.Length > 1 ? parts[1].Length : 0];
        return key.Length <= MaxLength && key == key.Trim() && parts.Length >= 2 && IsKeyType(parts[0])
            && Convert.TryFromBase64String(parts[1], buffer, out var written) && written > 0 && (parts.Length < 3 || parts[2].Length <= MaxTitle)
                ? key
                : throw new FormatException("A key must be one public key line: a type such as ssh-ed25519, a base64 body and an optional short comment.");
    }

    private static bool IsKeyType(string type)
        => type.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '@' or '.') && (type.StartsWith("ssh-", StringComparison.Ordinal) || type.StartsWith("ecdsa-", StringComparison.Ordinal) || type.StartsWith("sk-", StringComparison.Ordinal));
}
