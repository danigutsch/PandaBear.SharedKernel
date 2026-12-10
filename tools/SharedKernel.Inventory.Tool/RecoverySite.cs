using System.Net;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of the existing test identities and data that a recovery check reads through the recovered services. It never provisions a user.</summary>
/// <param name="Authentik">The Authentik section, or <see langword="null"/> when not declared.</param>
/// <param name="Vaultwarden">The Vaultwarden section, or <see langword="null"/> when not declared.</param>
internal sealed record RecoverySite(RecoveryAuthentikSite? Authentik, RecoveryVaultwardenSite? Vaultwarden)
{
    /// <summary>Reads and validates the whole declaration, every section of it, before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<RecoverySite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version"], ["authentik", "vaultwarden"], ct).ConfigureAwait(false);
        return root.Count > 1 ? new(root.TryGetValue("authentik", out var authentik) ? RecoveryAuthentikSite.Read(authentik) : null, root.TryGetValue("vaultwarden", out var vault) ? RecoveryVaultwardenSite.Read(vault) : null)
            : throw new FormatException("Declare at least one service section.");
    }

    /// <summary>Reads the optional <c>address</c> of a section: a literal IPv4 or IPv6 address that is not a wildcard.</summary>
    /// <exception cref="FormatException">The address is not such a literal.</exception>
    internal static IPAddress? Address(Dictionary<string, YamlValue> fields)
        => !fields.TryGetValue("address", out var value) ? null
            : IPAddress.TryParse(Text(value), out var address) && !Text(value).Contains('%', StringComparison.Ordinal) && !IPAddress.Any.Equals(address) && !IPAddress.IPv6Any.Equals(address) ? address
            : throw new FormatException("address must be a literal IPv4 or IPv6 address.");
}
