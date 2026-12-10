using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one Immich instance, the administrator and settings to converge on it, and how photographs are checked and imported.</summary>
/// <param name="Server">The instance origin; HTTPS, or plain HTTP only for a loopback address, because a password and a key travel in requests.</param>
/// <param name="Admin">The declared administrator and settings, or <see langword="null"/> when the declaration has no <c>admin</c> section.</param>
/// <param name="Settings">The declared server settings; empty when the declaration has no <c>settings</c> section.</param>
/// <param name="Photos">The declared photo checks and import, or <see langword="null"/> when the declaration has no <c>photos</c> section.</param>
internal sealed record ImmichSite(Uri Server, ImmichAdminDeclaration? Admin, ImmichSettingsDeclaration Settings, ImmichPhotosDeclaration? Photos)
{
    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<ImmichSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw new FormatException("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "server"], ["admin", "settings", "photos"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw new FormatException("Only version 1 is supported.");
        }

        var admin = root.TryGetValue("admin", out var adminNode) ? ImmichAdminDeclaration.Read(adminNode) : null;
        var settings = root.TryGetValue("settings", out var settingsNode) ? ImmichSettingsDeclaration.Read(settingsNode) : ImmichSettingsDeclaration.Empty;
        if (settings.Want.Count > 0 && admin is null)
        {
            throw new FormatException("settings need an admin section: only the administrator can change them.");
        }

        var photos = root.TryGetValue("photos", out var photosNode) ? ImmichPhotosDeclaration.Read(photosNode) : null;
        return new(Origin(Text(root["server"])), admin, settings, photos);
    }

    /// <summary>Reads the name of an environment variable that holds a credential.</summary>
    /// <exception cref="FormatException">The value looks like a credential or an assignment rather than a variable name.</exception>
    internal static string Reference(YamlValue value)
        => Text(value) is { Length: <= 128 } name && !name.Contains('=', StringComparison.Ordinal) && !name.Any(char.IsWhiteSpace)
            ? name : throw new FormatException("A credential must be named by an environment variable, never held by the declaration.");

    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw new FormatException("server must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");
}
