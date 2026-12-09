using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the machine-readable blocking report, which holds names and counts but no credential, token or answer address.</summary>
internal static class AdblockReport
{
    /// <summary>Renders one command's outcome.</summary>
    /// <param name="command">The command verb.</param>
    /// <param name="ok">Whether the command succeeded.</param>
    /// <param name="site">The declaration.</param>
    /// <param name="plan">The comparison the command made.</param>
    /// <param name="proof">The resolution proof, when the command took one.</param>
    /// <param name="actions">The changes that were made, when the command applied any.</param>
    internal static JsonObject Create(string command, bool ok, AdblockDeclaration site, AdblockPlan plan, AdblockProof? proof, JsonArray? actions)
    {
        var report = new JsonObject
        {
            ["command"] = command,
            ["ok"] = ok,
            ["mode"] = site.Enforce ? "enforce" : "design_only",
            ["assertion_mode"] = site.Enabled ? "enforce" : "report_only",
            ["blocking"] = new JsonObject
            {
                ["desired_enabled"] = site.Enabled,
                ["live_enable_blocking"] = plan.Live.Enabled,
                ["desired_blocking_type"] = site.BlockingType,
                ["live_blocking_type"] = plan.Live.Type,
                ["block_list_zone_count"] = plan.Live.Zones
            },
            ["blocklist_urls"] = Comparison(plan.Urls, AdblockPlan.Display),
            ["blocking_bypass_list"] = Comparison(plan.Bypass, value => value),
            ["allow_fqdns"] = Comparison(plan.Allow, value => value),
            ["block_fqdns"] = Comparison(plan.Block, value => value),
            ["drift"] = new JsonArray(plan.Drift.Select(item => (JsonNode?)new JsonObject { ["kind"] = item.Kind, ["values"] = AdblockPlan.Names(item.Values) }).ToArray()),
            ["changes"] = plan.Changes
        };
        if (command == "plan")
        {
            report["planned_actions"] = plan.Actions();
        }

        if (actions is not null)
        {
            report["actions"] = actions;
        }

        if (proof is not null)
        {
            report["resolution_proof"] = proof.ToJson(site.BlockingType);
        }

        return report;
    }

    private static JsonObject Comparison(AdblockComparison comparison, Func<string, string> show) => new()
    {
        ["missing"] = AdblockPlan.Names(comparison.Missing.Select(show)),
        ["unmanaged"] = AdblockPlan.Names(comparison.Unmanaged.Select(show)),
        ["matching"] = AdblockPlan.Names(comparison.Matching.Select(show))
    };
}
