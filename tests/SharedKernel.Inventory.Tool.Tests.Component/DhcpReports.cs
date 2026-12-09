using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Reads the parts of a DHCP report that tests assert on.</summary>
internal static class DhcpReports
{
    /// <summary>Gets each action as its name followed by the hardware address it acts on, when it has one.</summary>
    internal static string[] ActionList(this JsonObject report, string key)
        => [.. report[key]!.AsArray().Select(item => (string)item!["action"]! + ((string?)item["mac"] is { } mac ? ":" + mac : ""))];

    /// <summary>Gets the hardware addresses in one reservation list of the report.</summary>
    internal static string[] Macs(this JsonObject report, string key) => [.. report[key]!.AsArray().Select(item => (string)item!["mac"]!)];

    /// <summary>Gets the hardware addresses in one reservation list nested one object deep.</summary>
    internal static string[] Macs(this JsonObject report, string section, string key) => [.. report[section]![key]!.AsArray().Select(item => (string)item!["mac"]!)];

    /// <summary>Gets the field names in one difference list of the report.</summary>
    internal static string[] DifferenceFields(this JsonObject report, string key) => [.. report[key]!.AsArray().Select(item => (string)item!["field"]!)];
}
