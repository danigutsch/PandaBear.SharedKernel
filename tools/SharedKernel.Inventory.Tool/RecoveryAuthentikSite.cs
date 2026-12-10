using System.Net;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the recovery check reads through a recovered Authentik: one existing test identity with its second factor, one confidential application and optionally one protected host.</summary>
/// <param name="Server">The instance origin.</param>
/// <param name="Address">The address to connect to instead of resolving the origin's name, or <see langword="null"/>. The TLS name and the <c>Host</c> header stay the origin's.</param>
/// <param name="Username">The existing test identity.</param>
/// <param name="PasswordReference">The name of the environment variable that holds its password.</param>
/// <param name="TotpReference">The name of the environment variable that holds the base32 secret of its enrolled authenticator.</param>
/// <param name="Application">The application whose code exchange is performed.</param>
/// <param name="ForwardAuth">A protected origin whose authenticated forward-authentication answer is read, or <see langword="null"/>.</param>
internal sealed record RecoveryAuthentikSite(Uri Server, IPAddress? Address, string Username, string PasswordReference, string TotpReference, RecoveryApplication Application, Uri? ForwardAuth)
{
    /// <summary>Reads the section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid or unsafe value.</exception>
    internal static RecoveryAuthentikSite Read(YamlValue node)
    {
        var fields = Fields(node, ["server", "username", "passwordRef", "totpSecretRef", "application"], ["address", "forwardAuth"]);
        var application = Fields(fields["application"], "slug", "clientId", "clientSecretRef", "redirectUri");
        var redirect = Text(application["redirectUri"]);
        return new(SmokeDeclaration.Origin(fields["server"]), RecoverySite.Address(fields), User(fields["username"]), SmokeDeclaration.Reference(fields["passwordRef"]), SmokeDeclaration.Reference(fields["totpSecretRef"]),
            new(SmokeDeclaration.Identifier(application["slug"], "application.slug"), SmokeDeclaration.Identifier(application["clientId"], "application.clientId"), SmokeDeclaration.Reference(application["clientSecretRef"]),
                Uri.TryCreate(redirect, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
                    ? uri : throw new FormatException("application.redirectUri must be the exact https callback, without credentials, query or fragment.")),
            fields.TryGetValue("forwardAuth", out var forward) ? SmokeDeclaration.Origin(forward) : null);
    }

    private static string User(YamlValue value)
        => Text(value) is { Length: <= 64 } user && user.All(static c => char.IsAsciiLetterOrDigit(c) || "-_.@+".Contains(c, StringComparison.Ordinal)) ? user : throw new FormatException("username is invalid.");
}
