using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads which server keys <c>.ssh/known_hosts</c> pins, and never changes the file. When a line can be read in two ways, it is no pin,
/// because Podman records the key of a server that it does not know without a question.
/// </summary>
internal static class KnownHosts
{
    private const string Target = ".ssh/known_hosts";
    private const string RevokedMarker = "@revoked";
    private static readonly RepositoryPath TargetPath = RepositoryPath.Parse(Target);

    /// <summary>Checks that the file of the account pins a key of a server.</summary>
    /// <param name="home">The home directory of the account.</param>
    /// <param name="name">The server as the file names it: <c>host</c> for the port 22, and <c>[host]:port</c> for another one.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The file has no such pin, revokes a key of the server, or can be changed by another account.</exception>
    public static async Task RequirePin(string home, string name, CancellationToken cancellationToken)
    {
        var file = await HomeWrite.Observe(new HomeDescent(home, TargetPath, AllowsGroupWrite: false), cancellationToken).ConfigureAwait(false);
        if (file?.SharedMode is { } mode && (mode & HomeFileModes.WritableByOthers) != 0)
        {
            throw new InvalidOperationException($"Other accounts can write to {Target}, so its keys are not trusted. Allow only its owner to write to it.");
        }

        if (Refusal(file is null ? string.Empty : Encoding.UTF8.GetString(file.Content.Span), name) is { } refusal)
        {
            throw new InvalidOperationException(refusal);
        }
    }

    /// <summary>Returns why a file does not pin a key of a server, or <see langword="null"/> when it does.</summary>
    /// <param name="text">The content of the file.</param>
    /// <param name="name">The server as the file names it.</param>
    public static string? Refusal(string text, string name)
    {
        // WHY: A revocation counts in every form that a program writes, also in one that Podman does not find.
        string[] forms = HasPort(name) ? [name] : [name, $"[{name}]", $"[{name}]:22"];
        HashSet<string> pinned = new(StringComparer.Ordinal);
        HashSet<string> revoked = new(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var words = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            switch (words)
            {
                case [RevokedMarker, var field, ..] when forms.Any(form => Names(field, form)):
                    return Revokes(name);
                case [RevokedMarker, _, var type, var key, ..] when KnownHostKey.Canonical(type, key) is { } canonical:
                    revoked.Add(canonical);
                    break;
                case [['@' or '#', ..], ..]:
                    break;
                case [var field, var type, var key, ..] when IsPin(field, name) && KnownHostKey.Canonical(type, key) is { } canonical:
                    pinned.Add(canonical);
                    break;
                default:
                    break;
            }
        }

        return pinned.Count == 0 ? Misses(name) : pinned.Overlaps(revoked) ? Revokes(name) : null;
    }

    private static string Misses(string name) =>
        $"{Target} has no key of {name}, and this step does not add one. Pin the key of the SSH server with a file of home-files that has the kind line and the target {Target}.";

    private static string Revokes(string name) =>
        $"{Target} revokes a key of {name}, so the connection is not used. Ask the operator of the server for its present key.";

    /// <summary>Reports whether a host field names the server in a form that every version of Podman finds, and excludes no host.</summary>
    /// <remarks>
    /// Podman reads the file with golang.org/x/crypto/ssh/knownhosts
    /// (https://github.com/golang/crypto/blob/master/ssh/knownhosts/knownhosts.go). Its <c>Normalize</c> gives the name that a hashed field
    /// must have: <c>host</c> for the port 22, and <c>[host]:port</c> for another one. Only an IPv6 address with the port 22 depends on the
    /// version: <c>[address]</c> before 0.42.0, and <c>address</c> since then. So its hash is no pin in either form. A plain field does not
    /// go through <c>Normalize</c>: every version finds <c>address</c>, and none reads a line with <c>[address]</c>, because a name that
    /// starts with a bracket needs a port.
    /// </remarks>
    private static bool IsPin(string field, string name) =>
        !field.Contains('!', StringComparison.Ordinal)
        && (IsHashed(field) ? HasPort(name) || !name.Contains(':', StringComparison.Ordinal) : field.Split(',').All(IsReadable))
        && Names(field, name);

    /// <summary>Reports whether a server is named with its port, as every one with another port than 22 is.</summary>
    private static bool HasPort(string name) => name.StartsWith('[', StringComparison.Ordinal);

    private static bool IsHashed(string field) => field.StartsWith('|', StringComparison.Ordinal);

    /// <summary>
    /// Reports whether a plain name has no bracket at its start, or is <c>[host]:port</c>. Another one makes Podman skip the whole line or
    /// refuse the file.
    /// </summary>
    private static bool IsReadable(string pattern) =>
        !HasPort(pattern)
        || (pattern[1..].Split("]:") is [var host, { Length: > 0 } port]
            && host.IndexOfAny(['[', ']']) < 0
            && port.All(char.IsAsciiDigit));

    /// <summary>
    /// Reports whether a host field has the name itself, plain or hashed. A pattern does not count. The case matters, because Podman
    /// compares it too.
    /// </summary>
    private static bool Names(string field, string name) =>
        IsHashed(field) ? IsHashOf(field, name) : field.Split(',').Contains(name, StringComparer.Ordinal);

    private static bool IsHashOf(string field, string name) =>
        field.Split('|') is ["", "1", var salt, var hash]
        && KnownHostKey.Decode(salt) is { } key
        && KnownHostKey.Decode(hash) is { } expected

        // WHY: OpenSSH defines the hashed host names with HMAC-SHA1. They hide the names and prove nothing.
        && CryptographicOperations.HmacData(HashAlgorithmName.SHA1, key, Encoding.UTF8.GetBytes(name)).AsSpan().SequenceEqual(expected);
}
