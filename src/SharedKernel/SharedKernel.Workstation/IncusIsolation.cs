using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>What isolates a guest of Incus: the settings that a new bridge and a new network device get, and how present ones differ from them.</summary>
/// <param name="bridge">The bridge.</param>
/// <param name="accessList">The network ACL of the guest.</param>
internal sealed class IncusIsolation(string bridge, string accessList)
{
    /// <summary>The setting that holds the address of a bridge or a network device.</summary>
    public const string AddressKey = "ipv4.address";

    /// <summary>The network device of the guest.</summary>
    public const string Device = "eth0";

    /// <summary>The settings of a new bridge besides its address.</summary>
    private static readonly (string Key, string Value)[] NewBridge =
        [("ipv4.nat", "false"), ("ipv4.routing", "false"), ("ipv6.address", "none"), ("dns.mode", "none"), ("raw.dnsmasq", "port=0")];

    /// <summary>What a new bridge does not set, and what would open it.</summary>
    private static readonly (string Key, string Value)[] UnsetOnBridge = [("bridge.external_interfaces", string.Empty), ("ipv4.routes", string.Empty)];

    /// <summary>Gets the settings of a new bridge besides its address, as arguments.</summary>
    public static IEnumerable<string> BridgeSettings => NewBridge.Select(Setting);

    /// <summary>Gets the settings of the network device of a new guest without its address.</summary>
    private (string Key, string Value)[] NewDevice =>
    [
        ("network", bridge), ("name", Device), ("security.mac_filtering", "true"), ("security.ipv4_filtering", "true"), ("security.ipv6_filtering", "true"),
        ("security.acls", accessList), ("security.acls.default.egress.action", "reject"), ("security.acls.default.ingress.action", "reject"),
    ];

    /// <summary>Returns the text of a setting, or an empty text without it.</summary>
    public static string Text(JsonElement values, string key) =>
        values.TryGetProperty(key, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>Returns the settings of the network device of a new guest, as arguments.</summary>
    /// <param name="address">The address of the guest.</param>
    public IEnumerable<string> DeviceSettings(string address) => [.. NewDevice[..2].Select(Setting), $"{AddressKey}={address}", .. NewDevice[2..].Select(Setting)];

    /// <summary>Returns the first way in which the settings of a bridge isolate a guest less than those of a new one, or <see langword="null"/>.</summary>
    public string? BridgeProblem(JsonElement configuration)
    {
        var (key, value) = Array.Find([.. NewBridge, .. UnsetOnBridge], setting => Text(configuration, setting.Key) != setting.Value);
        if (key is null && Text(configuration, "ipv4.firewall") == "false")
        {
            (key, value) = ("ipv4.firewall", string.Empty);
        }

        return key is null
            ? null
            : $"The bridge {bridge} has the setting {key} '{UntrustedText.Shown(Text(configuration, key))}' and not '{value}', so it does not isolate the guest like a new one. Run 'sudo incus network set {bridge} {key}={value}', or remove the guest and the bridge. Then run this command again.";
    }

    /// <summary>Returns the first way in which a guest is less isolated than a new one, or <see langword="null"/>.</summary>
    public string? GuestProblem(JsonElement instance)
    {
        if (instance.GetProperty("profiles") is { ValueKind: JsonValueKind.Array } profiles && profiles.GetArrayLength() > 0)
        {
            return $"it uses the profile {UntrustedText.Shown(profiles[0].GetString())}";
        }

        var devices = instance.GetProperty("devices");
        foreach (var other in devices.EnumerateObject().Where(static other => other.Name != Device && Text(other.Value, "type") is "nic" or "proxy"))
        {
            return $"it has the further device {UntrustedText.Shown(other.Name)} of the type {Text(other.Value, "type")}";
        }

        if (!devices.TryGetProperty(Device, out var network))
        {
            return $"it has no network device {Device}";
        }

        (string Key, string Value)[] expected = [("type", "nic"), .. NewDevice];
        var extra = network.EnumerateObject().Select(static setting => setting.Name)
            .Where(key => IsAccessKey(key) && key != AddressKey && !expected.Any(setting => setting.Key == key)).Select(static key => (Key: key, Value: string.Empty));
        var (name, value) = expected.Concat(extra).FirstOrDefault(setting => Text(network, setting.Key) != setting.Value);
        return name is null ? null : $"its network device has {UntrustedText.Shown(name)} '{UntrustedText.Shown(Text(network, name))}' and not '{value}'";
    }

    private static string Setting((string Key, string Value) setting) => $"{setting.Key}={setting.Value}";

    // WHY: A key that Incus adds to a device for itself, such as the address of the hardware, says nothing about the isolation.
    private static bool IsAccessKey(string key) =>
        key.StartsWith("security.", StringComparison.Ordinal) || key.StartsWith("ipv4.", StringComparison.Ordinal)
        || key.StartsWith("ipv6.", StringComparison.Ordinal) || key.StartsWith("vlan", StringComparison.Ordinal);
}
