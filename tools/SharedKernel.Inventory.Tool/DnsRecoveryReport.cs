using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders the state of one override as JSON.</summary>
internal static class DnsRecoveryReport
{
    /// <summary>Renders the plan of one service at one target.</summary>
    /// <param name="verb">The command that produced it.</param>
    /// <param name="service">The service key.</param>
    /// <param name="target">The target key.</param>
    /// <param name="plan">The state read from the server.</param>
    internal static JsonObject Create(string verb, string service, string target, DnsRecoveryPlan plan)
        => new()
        {
            ["command"] = verb,
            ["service"] = service,
            ["target"] = target,
            ["zone"] = plan.Zone,
            ["create"] = plan.Create,
            ["converged"] = plan.Converged,
            ["record"] = Record(plan.Record),
            ["current"] = plan.Current is null ? null : Record(plan.Current)
        };

    private static JsonObject Record(AuthoritativeDnsRecord record)
        => new()
        {
            ["name"] = record.Name,
            ["type"] = "A",
            ["ttl"] = record.Ttl,
            ["ip"] = ((DnsAddressData)record.Data).Address,
            ["comments"] = record.Comments,
            ["disabled"] = record.Disabled
        };
}
