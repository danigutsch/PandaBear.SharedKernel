using System.Globalization;
using System.Security.Cryptography;

namespace SharedKernel.Workstation;

/// <summary>The SSH host key of the guest, as the host records it in a file of the form of <c>known_hosts</c>.</summary>
internal static class GuestHostKey
{
    private const string Type = "ssh-ed25519";

    /// <summary>Returns the line for the guest from the content of its public host key file, which is one ed25519 key with an optional comment.</summary>
    /// <param name="address">The address of the guest.</param>
    /// <param name="port">The port of its SSH server.</param>
    /// <param name="publicKey">What the guest returned.</param>
    /// <exception cref="InvalidOperationException">The guest returned something else.</exception>
    public static string Line(string address, int port, string publicKey) =>
        PublicKey(publicKey) is { } key
            ? $"{Host(address, port)} {key}\n"
            : throw new InvalidOperationException("The guest did not return one ed25519 host public key.");

    /// <summary>Returns the type and the key of a public key file without its comment, or <see langword="null"/> when it is not one ed25519 key.</summary>
    public static string? PublicKey(string text)
    {
        var fields = text.TrimEnd('\n').Split(' ');
        return fields is [Type, var key, ..] && fields.Length <= 3 && SshText.IsEd25519Key(key) && fields.Skip(2).All(IsComment) ? $"{Type} {key}" : null;
    }

    /// <summary>Reports whether a record is one line with an ed25519 key for the guest.</summary>
    public static bool IsRecord(string text, string address, int port) =>
        Host(address, port) + " " is var host && text.StartsWith(host, StringComparison.Ordinal) && PublicKey(text[host.Length..]) is not null;

    /// <summary>Returns the name by which <c>known_hosts</c> finds the guest.</summary>
    public static string Host(string address, int port) => port == 22 ? address : string.Create(CultureInfo.InvariantCulture, $"[{address}]:{port}");

    /// <summary>Returns the fingerprint that OpenSSH prints for the key of a line, or <c>unreadable</c>.</summary>
    public static string Fingerprint(string line) =>
        line.TrimEnd('\n').Split(' ') is [_, Type, var key] && SshText.IsEd25519Key(key)
            ? "SHA256:" + Convert.ToBase64String(SHA256.HashData(Convert.FromBase64String(key))).TrimEnd('=')
            : "unreadable";

    /// <summary>Describes the change of the record. A replacement names both keys.</summary>
    /// <param name="guest">The name of the guest.</param>
    /// <param name="file">The record.</param>
    /// <param name="recorded">The present content, or <see langword="null"/>.</param>
    /// <param name="current">The line for the present key of the guest.</param>
    public static string Change(string guest, string file, string? recorded, string current) => recorded is null
        ? $"record the SSH host key of the guest {guest} ({Fingerprint(current)}) in {file}"
        : $"replace the recorded SSH host key of the guest {guest} ({Fingerprint(recorded)}) with its present one ({Fingerprint(current)}) in {file}";

    private static bool IsComment(string text) =>
        text.Length > 0 && text.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '@' or '-');
}
