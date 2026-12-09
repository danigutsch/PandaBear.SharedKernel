using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of the ntfy servers, the devices that each have their own user, and an optional drill reader.</summary>
/// <param name="Servers">The declared server origins by name, <c>primary</c> and optionally <c>standby</c>.</param>
/// <param name="Devices">The declared devices, unique without regard to case.</param>
/// <param name="Drill">The drill reader, or <see langword="null"/> when none is declared.</param>
internal sealed record NtfyDeviceSite(IReadOnlyDictionary<string, Uri> Servers, IReadOnlyList<NtfyDevice> Devices, NtfyDrill? Drill)
{
    private const int MaxLength = 64;

    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<NtfyDeviceSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw Invalid("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "servers", "devices"], ["drill"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw Invalid("Only version 1 is supported.");
        }

        var servers = ReadServers(root["servers"]);
        var devices = Items(root["devices"]).Select(item => ReadDevice(item, servers)).ToArray();
        if (devices.Length == 0 || devices.Select(static device => device.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != devices.Length)
        {
            throw Invalid("devices must list at least one device, each name once.");
        }

        return new(servers, devices, root.TryGetValue("drill", out var drill) ? ReadDrill(drill, servers) : null);
    }

    private static Dictionary<string, Uri> ReadServers(YamlValue node)
    {
        var fields = Fields(node, ["primary"], ["standby"]);
        return fields.ToDictionary(static pair => pair.Key, static pair => Origin(Text(pair.Value)), StringComparer.Ordinal);
    }

    private static NtfyDevice ReadDevice(YamlValue node, Dictionary<string, Uri> servers)
    {
        var fields = Fields(node, "name", "passwordRef", "reads");
        var reads = Items(fields["reads"]).Select(item => ReadTopic(item, servers)).ToArray();
        if (reads.Length == 0 || reads.Distinct().Count() != reads.Length)
        {
            throw Invalid("A device must list at least one topic to read, each server and topic once.");
        }

        return new(UserName(fields["name"]), Reference(fields["passwordRef"]), reads);
    }

    private static NtfyDrill ReadDrill(YamlValue node, Dictionary<string, Uri> servers)
    {
        var fields = Fields(node, "server", "user", "passwordRef", "topic");
        return new(ServerName(fields["server"], servers), UserName(fields["user"]), Reference(fields["passwordRef"]), TopicName(fields["topic"]));
    }

    private static NtfyTopicRead ReadTopic(YamlValue node, Dictionary<string, Uri> servers)
    {
        var fields = Fields(node, "server", "topic");
        return new(ServerName(fields["server"], servers), TopicName(fields["topic"]));
    }

    private static string ServerName(YamlValue value, Dictionary<string, Uri> servers)
        => servers.ContainsKey(Text(value)) ? Text(value) : throw Invalid("A server must name one of the declared servers.");

    private static string UserName(YamlValue value)
        => Text(value) is { Length: <= MaxLength } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '+' or '@') ? name : throw Invalid("A user name is invalid.");

    private static string TopicName(YamlValue value)
        => Text(value) is { Length: <= MaxLength } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? name : throw Invalid("A topic name is invalid.");

    private static string Reference(YamlValue value)
        => Text(value) is { Length: <= 128 } name && !name.Contains('=', StringComparison.Ordinal) && !name.Any(char.IsWhiteSpace)
            ? name : throw Invalid("passwordRef must name an environment variable, not hold a password.");

    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw Invalid("A server must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");

    private static FormatException Invalid(string message) => new(message);
}
