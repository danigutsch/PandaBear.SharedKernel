using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of what the Forgejo sign-in smoke check proves, without any API token.</summary>
/// <param name="Server">The instance origin.</param>
/// <param name="Oidc">The OpenID Connect sign-in, or <see langword="null"/> when Forgejo offers none.</param>
/// <param name="BreakGlass">The local account whose password must authenticate, or <see langword="null"/> when none is declared.</param>
/// <param name="MetricsRequireBearer">Whether anonymous access to <c>/metrics</c> must be refused with 401.</param>
/// <param name="StoreProofs">The metrics store questions that must hold, or <see langword="null"/> when none are declared.</param>
internal sealed record ForgejoSmokeSite(Uri Server, ForgejoSmokeOidc? Oidc, SmokeBreakGlass? BreakGlass, bool MetricsRequireBearer, StoreProofs? StoreProofs = null)
{
    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<ForgejoSmokeSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "server"], ["oidc", "breakGlass", "metricsRequireBearer", "storeProofs"], ct).ConfigureAwait(false);
        return new(SmokeDeclaration.Origin(root["server"]), root.TryGetValue("oidc", out var oidc) ? ReadOidc(oidc) : null,
            root.TryGetValue("breakGlass", out var glass) ? SmokeDeclaration.BreakGlass(glass) : null,
            root.TryGetValue("metricsRequireBearer", out var metrics) && Flag(metrics), root.TryGetValue("storeProofs", out var proofs) ? StoreProofs.Read(proofs) : null);
    }

    private static ForgejoSmokeOidc ReadOidc(YamlValue node)
    {
        var fields = Fields(node, "provider", "slug", "source", "clientId", "secretRef");
        return new(SmokeDeclaration.Origin(fields["provider"]), SmokeDeclaration.Identifier(fields["slug"], "oidc.slug"), SmokeDeclaration.Identifier(fields["source"], "oidc.source"),
            SmokeDeclaration.Identifier(fields["clientId"], "oidc.clientId"), SmokeDeclaration.Reference(fields["secretRef"]));
    }
}
