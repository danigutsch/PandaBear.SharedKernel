using System.Net;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the recovery check reads through a recovered Vaultwarden: one existing test account, one of its vault items and that item's encrypted attachment.</summary>
/// <param name="Server">The vault origin.</param>
/// <param name="Address">The address to connect to instead of resolving the origin's name, or <see langword="null"/>.</param>
/// <param name="Email">The address of the existing test account; the profile it signs in to must be this one.</param>
/// <param name="UserId">The account's user id, which names its personal API key (<c>user.&lt;id&gt;</c>).</param>
/// <param name="ApiKeyReference">The name of the environment variable that holds the account's personal API key secret; the declaration never holds it.</param>
/// <param name="CipherId">The id of the vault item that must exist.</param>
/// <param name="AttachmentId">The id of the item's attachment.</param>
/// <param name="AttachmentSha256">The SHA-256 of the attachment as the server stores it, encrypted: 64 lower-case hexadecimal digits.</param>
internal sealed record RecoveryVaultwardenSite(Uri Server, IPAddress? Address, string Email, string UserId, string ApiKeyReference, string CipherId, string AttachmentId, string AttachmentSha256)
{
    /// <summary>Reads the section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid or unsafe value.</exception>
    internal static RecoveryVaultwardenSite Read(YamlValue node)
    {
        var fields = Fields(node, ["server", "email", "userId", "apiKeyRef", "cipherId", "attachment"], ["address"]);
        var attachment = Fields(fields["attachment"], "id", "sha256");
        return new(SmokeDeclaration.Origin(fields["server"]), RecoverySite.Address(fields), Mailbox(fields["email"]), Guid(fields["userId"], "userId"), SmokeDeclaration.Reference(fields["apiKeyRef"]),
            Guid(fields["cipherId"], "cipherId"), SmokeDeclaration.Identifier(attachment["id"], "attachment.id"),
            Text(attachment["sha256"]) is { Length: 64 } digest && digest.All(static c => char.IsAsciiHexDigitLower(c)) ? digest : throw new FormatException("attachment.sha256 must be 64 lower-case hexadecimal digits."));
    }

    private static string Mailbox(YamlValue value)
        => Text(value) is { Length: <= 254 } email && email.Count(static c => c == '@') == 1 && email[0] != '@' && email[^1] != '@' && !email.Any(char.IsWhiteSpace) ? email : throw new FormatException("email is invalid.");

    private static string Guid(YamlValue value, string name)
        => System.Guid.TryParseExact(Text(value), "D", out var id) && id.ToString("D") == Text(value) ? Text(value) : throw new FormatException($"{name} must be a lower-case UUID.");
}
