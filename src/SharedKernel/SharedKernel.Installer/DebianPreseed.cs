using System.Text.RegularExpressions;
using SharedKernel.Results;
using SharedKernel.Encodings;

namespace SharedKernel.Installer;

/// <summary>Renders a Debian installer preseed using site-owned storage policy.</summary>
public static partial class DebianPreseed
{
    /// <summary>Public preseed requesting interactive installation. It supplies no account, partition selection or credential.</summary>
    public static string InteractiveSeed => "d-i auto-install/enable boolean false\nd-i debconf/priority select high\n";

    /// <summary>Renders the storage and account fields in a trusted preseed template.</summary>
    /// <param name="template">The preseed template.</param>
    /// <param name="storage">Reviewed native partitioning fragment with the site's disk selection safeguards.</param>
    /// <param name="account">Unprivileged installation account.</param>
    /// <param name="fullName">Account display name.</param>
    /// <param name="sshPublicKey">The account's Ed25519 public key, optionally followed by a comment.</param>
    /// <returns>Private preseed configuration or a validation error without input values.</returns>
    public static Result<string> Render(string template, string storage, string account, string fullName, string sshPublicKey)
    {
        if (string.IsNullOrEmpty(account) || account == "root" || !AccountName().IsMatch(account))
        {
            return SeedTemplate.Invalid("account", "Supply an unprivileged lowercase account name.");
        }

        if (string.IsNullOrWhiteSpace(fullName) || !fullName.All(static c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '.'))
        {
            return SeedTemplate.Invalid("fullName", "Supply a name containing letters, digits, spaces, periods or hyphens.");
        }

        var parts = sshPublicKey?.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts is not { Length: >= 2 } || parts[0] != "ssh-ed25519" || sshPublicKey!.Any(char.IsControl)
            || !IsEd25519Key(parts[1]))
        {
            return SeedTemplate.Invalid("sshPublicKey", "Supply a valid Ed25519 public key.");
        }

        if (string.IsNullOrWhiteSpace(storage) || storage.Contains("__", StringComparison.Ordinal))
        {
            return SeedTemplate.Invalid("storage", "Supply a complete reviewed storage fragment.");
        }

        return SeedTemplate.Render(template, new(StringComparer.Ordinal)
        {
            ["STORAGE"] = storage.TrimEnd(),
            ["ACCOUNT"] = account,
            ["FULL_NAME"] = fullName,
            ["PUBLIC_KEY"] = parts[1]
        }, yaml: false);
    }

    private static bool IsEd25519Key(string encoded)
    {
        Span<byte> blob = stackalloc byte[51];
        return Convert.TryFromBase64String(encoded, blob, out var length)
            && length == blob.Length
            && SshKeyBlob.IsExactly("ssh-ed25519", blob)
            && string.Equals(Convert.ToBase64String(blob), encoded, StringComparison.Ordinal);
    }

    [GeneratedRegex("^[a-z_][a-z0-9_-]{0,30}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex AccountName();
}
