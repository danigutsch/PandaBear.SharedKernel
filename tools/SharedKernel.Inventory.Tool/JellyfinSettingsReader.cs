using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared members of the named configuration documents. Members the site does not declare are never read, written or judged.</summary>
internal static class JellyfinSettingsReader
{
    private static readonly Dictionary<string, Dictionary<string, (string Json, string Kind)>> Tables = new(StringComparer.Ordinal)
    {
        ["network"] = new(StringComparer.Ordinal)
        {
            ["knownProxies"] = ("KnownProxies", "hosts"),
            ["localNetworkSubnets"] = ("LocalNetworkSubnets", "addresses"),
            ["enableRemoteAccess"] = ("EnableRemoteAccess", "flag"),
            ["enableUpnp"] = ("EnableUPnP", "flag"),
            ["autoDiscovery"] = ("AutoDiscovery", "flag")
        },
        ["encoding"] = new(StringComparer.Ordinal)
        {
            ["enableThrottling"] = ("EnableThrottling", "flag"),
            ["enableSegmentDeletion"] = ("EnableSegmentDeletion", "flag"),
            ["hardwareAccelerationType"] = ("HardwareAccelerationType", "text"),
            ["qsvDevice"] = ("QsvDevice", "text"),
            ["enableHardwareEncoding"] = ("EnableHardwareEncoding", "flag"),
            ["hardwareDecodingCodecs"] = ("HardwareDecodingCodecs", "codecs")
        }
    };

    /// <summary>Gets the declaration keys that name a configuration document.</summary>
    internal static IEnumerable<string> Documents => Tables.Keys;

    /// <exception cref="FormatException">The document declares nothing, an unknown member or a value of the wrong kind.</exception>
    internal static JellyfinSettings Read(string document, YamlValue node)
    {
        var table = Tables[document];
        var fields = Fields(node, [], [.. table.Keys]);
        if (fields.Count == 0)
        {
            throw JellyfinSiteReader.Invalid($"{document} must declare at least one setting, or be left out.");
        }

        var wanted = new JsonObject();
        foreach (var (name, value) in fields)
        {
            var (json, kind) = table[name];
            wanted[json] = kind switch
            {
                "flag" => JsonValue.Create(Flag(value)),
                "text" => JsonValue.Create(Short(value)),
                _ => List(value, kind)
            };
        }

        return new(document, wanted);
    }

    private static JsonArray List(YamlValue value, string kind)
    {
        var items = Items(value).Select(item => Entry(item, kind)).ToArray();
        return items.Distinct(StringComparer.Ordinal).Count() == items.Length ? new JsonArray([.. items.Select(static item => JsonValue.Create(item))]) : throw JellyfinSiteReader.Invalid("A list may not repeat an entry.");
    }

    private static string Entry(YamlValue value, string kind)
    {
        var text = Short(value);
        var valid = kind switch
        {
            "addresses" => IsAddressOrNetwork(text),
            "hosts" => IsAddressOrNetwork(text) || text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-'),
            _ => text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
        };
        return valid ? text : throw JellyfinSiteReader.Invalid("A list entry is not an address, network, host name or codec name.");
    }

    private static bool IsAddressOrNetwork(string text) => IPAddress.TryParse(text, out _) || (text.Contains('/', StringComparison.Ordinal) && IPNetwork.TryParse(text, out _));

    private static string Short(YamlValue value) => Text(value) is { Length: <= 255 } text ? text : throw JellyfinSiteReader.Invalid("A setting value is longer than 255 characters.");
}
