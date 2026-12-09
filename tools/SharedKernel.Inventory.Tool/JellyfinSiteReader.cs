using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the versioned Jellyfin declaration with exact keys, and credentials only as environment variable references.</summary>
internal static class JellyfinSiteReader
{
    private const string DefaultDevice = "sharedkernel-inventory";

    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<JellyfinSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw Invalid("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)),
            ["version", "endpoint", "administrator", "wizard"], ["deviceId", "network", "encoding", "users", "libraries"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw Invalid("Only version 1 is supported.");
        }

        var settings = new List<JellyfinSettings>();
        foreach (var document in JellyfinSettingsReader.Documents.Where(root.ContainsKey))
        {
            settings.Add(JellyfinSettingsReader.Read(document, root[document]));
        }

        var site = new JellyfinSite(Origin(Text(root["endpoint"])), root.TryGetValue("deviceId", out var device) ? Device(device) : DefaultDevice, ReadAdministrator(root["administrator"]),
            ReadWizard(root["wizard"]), settings, root.TryGetValue("users", out var users) ? JellyfinRosterReader.Read(users) : null,
            root.TryGetValue("libraries", out var libraries) ? JellyfinLibraryReader.Read(libraries) : []);
        RequireDistinctReferences(site);
        RequireNoRosterAdministrator(site);
        return site;
    }

    /// <summary>Reads an environment variable name and refuses a value that looks like the secret itself.</summary>
    /// <exception cref="FormatException">The value is not a plausible variable name.</exception>
    internal static string Reference(YamlValue value)
        => Text(value) is { Length: <= 128 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_') && !char.IsAsciiDigit(name[0])
            ? name : throw Invalid("A password reference must name an environment variable, not hold a password.");

    /// <summary>Reads a user name.</summary>
    /// <exception cref="FormatException">The name is longer than 64 characters or starts or ends with a space.</exception>
    internal static string UserName(YamlValue value)
        => Text(value) is { Length: <= 64 } name && name == name.Trim() ? name : throw Invalid("A user name is invalid.");

    /// <summary>Creates the error for a declaration that is not accepted.</summary>
    internal static FormatException Invalid(string message) => new(message);

    private static JellyfinAdministrator ReadAdministrator(YamlValue node)
    {
        var fields = Fields(node, ["name", "passwordRef"], ["previousPasswordRef"]);
        return new(UserName(fields["name"]), Reference(fields["passwordRef"]), fields.TryGetValue("previousPasswordRef", out var previous) ? Reference(previous) : null);
    }

    private static JellyfinWizard ReadWizard(YamlValue node)
    {
        var fields = Fields(node, "serverName", "uiCulture", "metadataCountryCode", "preferredMetadataLanguage", "enableRemoteAccess", "enableAutomaticPortMapping");
        if (Text(fields["serverName"]).Length > 64 || Text(fields["uiCulture"]).Length > 16 || Text(fields["metadataCountryCode"]).Length != 2 || Text(fields["preferredMetadataLanguage"]).Length > 16)
        {
            throw Invalid("The wizard answers are invalid.");
        }

        return new(new JsonObject
        {
            ["ServerName"] = Text(fields["serverName"]),
            ["UICulture"] = Text(fields["uiCulture"]),
            ["MetadataCountryCode"] = Text(fields["metadataCountryCode"]),
            ["PreferredMetadataLanguage"] = Text(fields["preferredMetadataLanguage"])
        }, new JsonObject
        {
            ["EnableRemoteAccess"] = Flag(fields["enableRemoteAccess"]),
            ["EnableAutomaticPortMapping"] = Flag(fields["enableAutomaticPortMapping"])
        });
    }

    private static string Device(YamlValue value)
        => Text(value) is { Length: <= 64 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') ? name : throw Invalid("deviceId may hold only letters, digits, hyphen, underscore and dot.");

    // A credential sent over plain HTTP is readable by the network, so only a loopback address may skip TLS.
    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri : throw Invalid("endpoint must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");

    private static void RequireDistinctReferences(JellyfinSite site)
    {
        var references = site.References.Concat(site.Administrator.PreviousPasswordRef is { } previous ? [previous] : []).ToArray();
        if (references.Distinct(StringComparer.Ordinal).Count() != references.Length)
        {
            throw Invalid("Every password reference must name a different environment variable.");
        }
    }

    // Declaring the administrator as an ordinary account would have the roster reset its password to a per-person secret.
    private static void RequireNoRosterAdministrator(JellyfinSite site)
    {
        if (site.Roster?.Accounts.Any(account => string.Equals(account.Name, site.Administrator.Name, StringComparison.OrdinalIgnoreCase)) == true)
        {
            throw Invalid("The administrator must not also be listed as an ordinary account.");
        }
    }
}
