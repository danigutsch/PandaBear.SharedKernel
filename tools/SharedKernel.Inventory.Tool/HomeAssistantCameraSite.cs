using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared MJPEG camera whose Home Assistant configuration entry the site wants.</summary>
/// <param name="Name">Title of the configuration entry; an existing entry of the handler with this title means the camera is present.</param>
/// <param name="Address">Pinned host name or IP address of the camera. It is never discovered or defaulted.</param>
/// <param name="Port">TCP port of the camera application.</param>
/// <param name="StreamPath">Absolute path of the MJPEG stream.</param>
/// <param name="StillPath">Absolute path of the still image.</param>
/// <param name="Username">Login of the camera application.</param>
/// <param name="PasswordRef">Name of the site-supplied environment variable that holds the application password.</param>
/// <param name="VerifyCertificate">Whether Home Assistant validates the camera application's certificate; a camera with a certificate of its own declares <see langword="false"/>.</param>
internal sealed record HomeAssistantCameraSite(string Name, string Address, int Port, string StreamPath, string StillPath, string Username, string PasswordRef, bool VerifyCertificate)
{
    /// <summary>Reads the camera and requires its address and credential reference to be declared rather than invented.</summary>
    /// <exception cref="FormatException">The address, port, path or credential reference is missing or unusable.</exception>
    internal static HomeAssistantCameraSite Read(YamlValue value)
    {
        var fields = Fields(value, ["name", "address", "username", "passwordRef", "port", "streamPath", "stillPath", "verifyCertificate"], []);
        var camera = new HomeAssistantCameraSite(Text(fields["name"]), Text(fields["address"]), Count(fields["port"], 65_535),
            Path(fields, "streamPath"), Path(fields, "stillPath"), Text(fields["username"]), Text(fields["passwordRef"]), Flag(fields["verifyCertificate"]));
        return camera.Port > 0 && Uri.CheckHostName(camera.Address) != UriHostNameType.Unknown && !camera.Address.Contains(':', StringComparison.Ordinal)
            && camera.Name.Length <= 255 && camera.Username.Length <= 255 && !camera.PasswordRef.Contains('=', StringComparison.Ordinal) ? camera : throw Invalid();
    }

    /// <summary>Builds the stream and still URLs of the camera application, which serves HTTPS with its own certificate.</summary>
    internal (string Stream, string Still) Urls()
    {
        var origin = $"https://{Address}:{Port}";
        return (origin + StreamPath, origin + StillPath);
    }

    private static string Path(Dictionary<string, YamlValue> fields, string key)
    {
        var path = Text(fields[key]);
        return path[0] == '/' && !path.StartsWith("//", StringComparison.Ordinal) && path.Length <= 255 && !path.Any(static c => char.IsWhiteSpace(c) || c is '?' or '#' or '\\')
            ? path : throw Invalid();
    }

    private static FormatException Invalid() => new("Invalid Home Assistant camera declaration.");
}
