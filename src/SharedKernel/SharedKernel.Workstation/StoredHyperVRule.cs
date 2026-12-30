using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>A Hyper-V firewall rule as the NetSecurity module of Windows prints it. An enumeration is its name or its number.</summary>
/// <param name="Name">The unique name.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="VmCreatorId">The creator of the virtual machines.</param>
/// <param name="Protocol">The protocol, or its number.</param>
/// <param name="LocalPorts">The ports and ranges.</param>
/// <param name="Direction">The direction of the traffic.</param>
/// <param name="Action">What the firewall does with the traffic.</param>
/// <param name="Enabled">Whether the rule is enabled.</param>
/// <param name="Priority">The priority; 0 when none is set.</param>
/// <param name="Profiles">The network profiles.</param>
/// <param name="LocalAddresses">The addresses of the host; none means any.</param>
/// <param name="RemoteAddresses">The addresses of the peers; none means any.</param>
/// <param name="RemotePorts">The ports of the peers; none means any.</param>
/// <param name="Source">Where the rule comes from.</param>
/// <param name="Status">Whether Windows enforces the rule.</param>
internal sealed record StoredHyperVRule(
    string Name,
    string DisplayName,
    string VmCreatorId,
    string Protocol,
    string[] LocalPorts,
    string Direction,
    string Action,
    string Enabled,
    int Priority,
    string Profiles,
    string[] LocalAddresses,
    string[] RemoteAddresses,
    string[] RemotePorts,
    string Source,
    string Status)
{
    /// <summary>Gets whether the rule comes from this host, not from a group policy.</summary>
    public bool IsLocal => Source is "Local" or "1";

    /// <summary>Gets whether a rule of the persistent store comes from this host. That store can leave the source out.</summary>
    public bool IsSavedLocally => IsLocal || Source is "Unknown" or "0";

    /// <summary>Gets whether Windows enforces the rule, or would while a port of it is in use.</summary>
    public bool IsEnforced => Status is "OK" or "Full" or "FullyEnforced" or "1" or "NoApplicablePorts" or "3";

    /// <summary>Reads one element of the output.</summary>
    /// <exception cref="KeyNotFoundException">A property is missing.</exception>
    /// <exception cref="InvalidOperationException">The element is not an object, its priority is not a number, or a list is an object.</exception>
    /// <exception cref="FormatException">The priority is not an integer.</exception>
    public static StoredHyperVRule Read(JsonElement row) => new(
        Scalar(row, "Name"),
        Scalar(row, "DisplayName"),
        Scalar(row, "VMCreatorId"),
        Scalar(row, "Protocol"),
        List(row, "LocalPorts"),
        Scalar(row, "Direction"),
        Scalar(row, "Action"),
        Scalar(row, "Enabled"),
        row.GetProperty("RulePriority").GetInt32(),
        Scalar(row, "Profiles"),
        List(row, "LocalAddresses"),
        List(row, "RemoteAddresses"),
        List(row, "RemotePorts"),
        Scalar(row, "PolicyStoreSourceType"),
        Scalar(row, "EnforcementStatus"));

    private static string Scalar(JsonElement row, string property) => row.GetProperty(property).ToString();

    private static string[] List(JsonElement row, string property)
    {
        var value = row.GetProperty(property);
        return value.ValueKind switch
        {
            JsonValueKind.Null => [],
            JsonValueKind.Array => [.. value.EnumerateArray().Select(static item => item.ToString())],
            JsonValueKind.Object => throw new InvalidOperationException($"{property} is not a list."),
            _ => [value.ToString()],
        };
    }
}
