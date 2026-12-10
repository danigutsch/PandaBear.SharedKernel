using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of what the Vaultwarden smoke check proves. It holds no credential, because the check needs none.</summary>
/// <param name="Server">The vault origin.</param>
/// <param name="Sso">The identity-provider application whose discovery document must match.</param>
/// <param name="WebauthnRpId">The host that the registered security keys were enrolled against, or <see langword="null"/> when the site registers none.</param>
internal sealed record VaultwardenSmokeSite(Uri Server, VaultwardenSmokeSso Sso, string? WebauthnRpId)
{
    /// <summary>Reads and validates the whole declaration before any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<VaultwardenSmokeSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "server", "sso"], ["webauthnRpId"], ct).ConfigureAwait(false);
        var sso = Fields(root["sso"], "provider", "slug");
        return new(SmokeDeclaration.Origin(root["server"]), new(SmokeDeclaration.Origin(sso["provider"]), SmokeDeclaration.Identifier(sso["slug"], "sso.slug")),
            root.TryGetValue("webauthnRpId", out var rp) ? Host(rp) : null);
    }

    private static string Host(YamlValue value)
        => Uri.CheckHostName(Text(value)) == UriHostNameType.Dns && Text(value).All(static c => !char.IsAsciiLetterUpper(c)) ? Text(value) : throw new FormatException("webauthnRpId must be a lower-case DNS host name.");
}
