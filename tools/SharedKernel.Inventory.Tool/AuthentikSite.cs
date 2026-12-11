using System.Text;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one Authentik instance, its API token reference, and what to govern on it.</summary>
/// <param name="Server">The instance origin; HTTPS, or plain HTTP only for a loopback address.</param>
/// <param name="Operator">The superuser account for commands that read complete listings or apply configuration, and its token reference.</param>
/// <param name="Delegate">The non-superuser account for delegated commands, or <see langword="null"/> when the declaration names none.</param>
/// <param name="Audit">The declared objects, or <see langword="null"/> when the declaration has no <c>audit</c> section.</param>
/// <param name="Blueprints">The declared blueprint instances, or <see langword="null"/> when the declaration has no <c>blueprints</c> section.</param>
/// <param name="People">The declared people, or <see langword="null"/> when the declaration has no <c>people</c> section.</param>
internal sealed record AuthentikSite(Uri Server, AccountCredential Operator, AccountCredential? Delegate, AuthentikAuditDeclaration? Audit, AuthentikBlueprintDeclaration? Blueprints, AuthentikPeopleDeclaration? People = null)
{
    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<AuthentikSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw new FormatException("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(SiteYaml.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "server", "operator"], ["delegate", "audit", "blueprints", "people"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw new FormatException("Only version 1 is supported.");
        }

        var delegated = root.TryGetValue("delegate", out var delegateNode) ? AccountCredential.Read(delegateNode) : null;
        if (delegated is not null && delegated.Account == AccountCredential.Read(root["operator"]).Account)
        {
            throw new FormatException("delegate must name a different account than operator.");
        }

        return new(Origin(Text(root["server"])), AccountCredential.Read(root["operator"]), delegated,
            root.TryGetValue("audit", out var audit) ? AuthentikAuditDeclaration.Read(audit) : null,
            root.TryGetValue("blueprints", out var blueprints) ? AuthentikBlueprintDeclaration.Read(blueprints) : null,
            root.TryGetValue("people", out var people) ? AuthentikPeopleDeclaration.Read(people) : null);
    }

    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw new FormatException("server must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");
}
