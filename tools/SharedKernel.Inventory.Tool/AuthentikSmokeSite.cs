using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.InfrastructureInventory;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of what the Authentik sign-in smoke check proves, without any credential of its own.</summary>
/// <param name="Server">The instance origin.</param>
/// <param name="Applications">The OAuth2 applications whose discovery document and authorization request are proven.</param>
/// <param name="ForwardAuth">The origins that must bounce an anonymous request to the Authentik authorization endpoint.</param>
/// <param name="BreakGlass">The local account whose password is submitted through the real login flow, or <see langword="null"/> when none is declared.</param>
/// <param name="StoreProofs">The metrics store questions that must hold, or <see langword="null"/> when none are declared.</param>
internal sealed record AuthentikSmokeSite(Uri Server, IReadOnlyList<AuthentikApplication> Applications, IReadOnlyList<Uri> ForwardAuth, SmokeBreakGlass? BreakGlass, StoreProofs? StoreProofs = null)
{
    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<AuthentikSmokeSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "server", "applications"], ["forwardAuth", "breakGlass", "storeProofs"], ct).ConfigureAwait(false);
        var applications = Items(root["applications"]).Select(Application).ToArray();
        var forward = root.TryGetValue("forwardAuth", out var hosts) ? Items(hosts).Select(static host => SmokeDeclaration.Origin(host)).ToArray() : [];
        if (applications.Length == 0 || applications.Select(static app => app.Slug).Distinct(StringComparer.Ordinal).Count() != applications.Length
            || forward.Select(static host => host.AbsoluteUri).Distinct(StringComparer.Ordinal).Count() != forward.Length)
        {
            throw new FormatException("applications must list at least one application, each slug once, and forwardAuth must list each origin once.");
        }

        return new(SmokeDeclaration.Origin(root["server"]), applications, forward, root.TryGetValue("breakGlass", out var glass) ? SmokeDeclaration.BreakGlass(glass) : null,
            root.TryGetValue("storeProofs", out var proofs) ? StoreProofs.Read(proofs) : null);
    }

    private static AuthentikApplication Application(YamlValue node)
    {
        var fields = Fields(node, "slug", "clientId", "redirectUri");
        return Uri.TryCreate(Text(fields["redirectUri"]), UriKind.Absolute, out var redirect) && redirect.Scheme == Uri.UriSchemeHttps && redirect.UserInfo.Length == 0
            && redirect.Fragment.Length == 0 && redirect.Query.Length == 0
                ? new(SmokeDeclaration.Identifier(fields["slug"], "An application slug"), SmokeDeclaration.Identifier(fields["clientId"], "A client id"), redirect)
                : throw new FormatException("An application redirectUri must be the exact https callback, without credentials, query or fragment.");
    }
}
