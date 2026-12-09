using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Coordinates the native administrative plan, explicit actions and authoritative DNS readback.</summary>
internal static class DnsRecordReconciliation
{
    /// <summary>Runs a read-only comparison or explicit apply followed by independent verification.</summary>
    internal static async Task<int> Execute(TextWriter output, DnsRecordInvocation operation, IReadOnlyList<PrimaryDnsZone> zones,
        TechnitiumApi api, AuthoritativeDnsReadback? reader, CancellationToken ct)
    {
        var mode = operation.Mode;
        var plan = await DnsRecordPlan.Read(api, zones, ct).ConfigureAwait(false);
        var report = new JsonObject { ["command"] = mode, ["base_url"] = operation.Origin, ["state_file"] = operation.Path, ["plan"] = DnsRecordReport.Plan(plan) };
        if (mode == "apply" && plan.Safe)
        {
            await plan.Apply(api, ct).ConfigureAwait(false);
            report["actions"] = DnsRecordReport.Actions(plan);
            plan = await DnsRecordPlan.Read(api, zones, ct).ConfigureAwait(false);
            report["final_plan"] = DnsRecordReport.Plan(plan);
        }

        var ok = mode switch { "plan" => true, "apply" => plan.Converged, _ => plan.Authoritative };
        if (reader is not null && plan.Converged)
        {
            var mismatches = new JsonArray();
            foreach (var zone in zones)
            {
                foreach (var record in zone.Records)
                {
                    if (!await reader.Verify(zone.Name, record, ct).ConfigureAwait(false))
                    {
                        ((ICollection<JsonNode?>)mismatches).Add(new JsonObject { ["zone"] = zone.Name, ["name"] = record.Name, ["type"] = record.Data.Type });
                    }
                }
            }

            report["dns_mismatches"] = mismatches;
            ok &= mismatches.Count == 0;
        }

        await output.WriteLineAsync(report.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
        return ok ? 0 : 1;
    }
}
