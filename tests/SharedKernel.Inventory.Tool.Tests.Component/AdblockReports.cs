using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Reads the parts of a blocking report that tests assert on.</summary>
internal static class AdblockReports
{
    /// <summary>Gets the kinds of the drift entries.</summary>
    internal static string[] Drift(this JsonObject report) => [.. report["drift"]!.AsArray().Select(item => (string)item!["kind"]!)];

    /// <summary>Gets the values of one array field of a nested object, such as <c>allow_fqdns.missing</c>.</summary>
    internal static string[] Values(this JsonObject report, string section, string key) => [.. report[section]![key]!.AsArray().Select(item => (string)item!)];

    /// <summary>Gets each planned or applied action as its action name, followed by the name it acts on when it has one.</summary>
    internal static string[] Actions(this JsonObject report, string key)
        => [.. report[key]!.AsArray().Select(item => (string)item!["action"]! + ((string?)item["fqdn"] is { } name ? ":" + name : ""))];

    /// <summary>Gets the names that the proof reports under one failure key.</summary>
    internal static string[] Proof(this JsonObject report, string key) => [.. report["resolution_proof"]![key]!.AsArray().Select(item => (string)item!)];
}
