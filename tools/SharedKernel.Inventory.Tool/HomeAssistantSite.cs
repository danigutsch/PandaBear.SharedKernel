using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Settings for the first owner and the native core configuration of a single declared site.</summary>
/// <param name="Origin">Site-owned Home Assistant origin.</param>
/// <param name="Username">Permanent normalized owner login.</param>
/// <param name="Name">Display name for first onboarding.</param>
/// <param name="Language">Language for initial onboarding.</param>
/// <param name="PasswordRef">Name of the site-supplied password environment variable.</param>
/// <param name="Location">Desired native location fields.</param>
internal sealed record HomeAssistantSite(Uri Origin, string Username, string Name, string Language, string PasswordRef, JsonObject Location)
{
    /// <summary>Gets the declared people, or null when the site declares none.</summary>
    internal IReadOnlyList<HomeAssistantPerson>? People { get; init; }

    /// <summary>Gets the declared camera, or null when the site declares none.</summary>
    internal HomeAssistantCameraSite? Camera { get; init; }

    /// <summary>Gets the declared configuration files, or null when the site declares none.</summary>
    internal HomeAssistantConfigurationSite? Configuration { get; init; }

    /// <summary>Gets the declared backup mount, or null when the site declares none.</summary>
    internal HomeAssistantBackupTargetSite? BackupTarget { get; init; }

    /// <summary>Gets the declared restore drill location, or null when the site declares none.</summary>
    internal HomeAssistantRestoreSite? Restore { get; init; }

    /// <summary>Reads and validates the entire site before opening credentials or contacting the appliance.</summary>
    /// <exception cref="FormatException">The declaration is missing, oversized, incomplete or contains an unsupported value.</exception>
    internal static async Task<HomeAssistantSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 65_536, ct).ConfigureAwait(false) ?? throw Invalid();
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "endpoint", "owner", "location"], ["people", "camera", "configuration", "backupTarget", "restore"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        { throw Invalid(); }
        var owner = Fields(root["owner"], "username", "name", "language", "passwordRef");
        var username = Text(owner["username"]);
        var reference = Text(owner["passwordRef"]);
        if (username != username.Trim() || username.Any(char.IsUpper) || username.Length > 255 || reference.Contains('=', StringComparison.Ordinal))
        {
            throw Invalid();
        }

        var site = new HomeAssistantSite(Endpoint(Text(root["endpoint"])), username, Text(owner["name"]), Text(owner["language"]), reference, ReadLocation(root["location"]))
        {
            People = root.TryGetValue("people", out var people) ? HomeAssistantPeople.Read(people, username, reference) : null,
            Camera = root.TryGetValue("camera", out var camera) ? HomeAssistantCameraSite.Read(camera) : null,
            Configuration = root.TryGetValue("configuration", out var configuration)
                ? HomeAssistantConfigurationSite.Read(configuration, Path.GetDirectoryName(Path.GetFullPath(path))!) : null,
            BackupTarget = root.TryGetValue("backupTarget", out var target) ? HomeAssistantBackupTargetSite.Read(target) : null,
            Restore = root.TryGetValue("restore", out var restore) ? HomeAssistantRestoreSite.Read(restore) : null
        };
        // The drill must never write to the location that the archive came from: that would overwrite the archive with a copy of itself and prove nothing.
        return site.Restore is not null && site.BackupTarget is not null && site.Restore.AgentId == "hassio." + site.BackupTarget.Name ? throw Invalid() : site;
    }

    private static Uri Endpoint(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0
            && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 && uri.AbsolutePath == "/" ? uri : throw Invalid();

    private static JsonObject ReadLocation(YamlValue value)
    {
        var fields = Fields(value, "latitude", "longitude", "elevation", "country", "time_zone");
        var country = Text(fields["country"]);
        var zone = Text(fields["time_zone"]);
        if (!int.TryParse(Text(fields["elevation"]), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var elevation)
            || country.Length != 2 || !country.All(char.IsAsciiLetterUpper) || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
        {
            throw Invalid();
        }

        return new JsonObject
        {
            ["latitude"] = Coordinate(Text(fields["latitude"]), 90),
            ["longitude"] = Coordinate(Text(fields["longitude"]), 180),
            ["elevation"] = elevation,
            ["country"] = country,
            ["time_zone"] = zone
        };
    }

    private static decimal Coordinate(string value, int bound)
    {
        var point = value.IndexOf('.', StringComparison.Ordinal);
        return point > 0 && value.Length - point > 4 && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var number) && number >= -bound && number <= bound ? number : throw Invalid();
    }

    private static FormatException Invalid() => new("Invalid Home Assistant site declaration.");
}
