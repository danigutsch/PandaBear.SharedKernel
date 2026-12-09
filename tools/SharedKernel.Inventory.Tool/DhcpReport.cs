using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the machine-readable DHCP report, which holds scope fields, addresses and counts but no credential or session.</summary>
internal static class DhcpReport
{
    /// <summary>Renders one command's outcome.</summary>
    /// <param name="command">The command verb.</param>
    /// <param name="ok">Whether the command succeeded.</param>
    /// <param name="site">The declaration.</param>
    /// <param name="plan">The comparison the command made, taken after the changes for <c>apply</c>.</param>
    /// <param name="actions">The changes that were made, when the command applied any, or the planned actions for <c>plan</c>.</param>
    internal static JsonObject Create(string command, bool ok, DhcpDeclaration site, DhcpPlan plan, JsonArray? actions)
    {
        var report = new JsonObject
        {
            ["command"] = command,
            ["ok"] = ok,
            ["state"] = site.Cutover ? "cutover" : "pre-cutover",
            ["problems"] = DhcpPlan.Names(plan.Problems),
            ["scope"] = new JsonObject { ["name"] = site.Scope.Name, ["present"] = plan.Present, ["enabled_as_reported"] = plan.Enabled },
            ["scope_differences"] = Differences(plan.Differences),
            ["missing_reservations"] = Reservations(plan.Missing),
            ["drifted_reservations"] = new JsonArray(plan.Drifted.Select(item => (JsonNode?)new JsonObject { ["mac"] = item.Declared.Mac, ["differences"] = Differences(item.Differences) }).ToArray()),
            ["unmanaged_reservations"] = Reservations(plan.Unmanaged),
            ["matching_reservations"] = Reservations(plan.Matching),
            ["declared_reservations"] = site.Scope.Reservations.Count,
            ["changes"] = plan.Changes
        };
        if (actions is not null)
        {
            report[command == "plan" ? "planned_actions" : "actions"] = actions;
        }

        return report;
    }

    /// <summary>Renders the declaration alone, for the <c>summary</c> command that touches no server.</summary>
    internal static JsonObject Summary(DhcpDeclaration site) => new()
    {
        ["command"] = "summary",
        ["cutover"] = site.Cutover,
        ["listener"] = new JsonObject { ["host_network"] = site.HostNetwork, ["published_udp_67"] = site.PublishedUdp67 },
        ["scope"] = new JsonObject
        {
            ["name"] = site.Scope.Name,
            ["fields"] = new JsonObject(site.Scope.Values().Select(item => KeyValuePair.Create(item.Field, (JsonNode?)JsonValue.Create(item.Value)))),
            ["reservations"] = Reservations(site.Scope.Reservations)
        }
    };

    private static JsonArray Differences(IEnumerable<DhcpDifference> items)
        => new(items.Select(item => (JsonNode?)new JsonObject { ["field"] = item.Field, ["actual"] = item.Actual, ["expected"] = item.Expected }).ToArray());

    private static JsonArray Reservations(IEnumerable<DhcpReservation> items)
        => new(items.Select(item => (JsonNode?)new JsonObject { ["mac"] = item.Mac, ["ip"] = item.Ip, ["host_name"] = item.HostName, ["comments"] = item.Comments }).ToArray());
}
