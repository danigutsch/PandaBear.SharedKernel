using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Validates the native readiness contract emitted by the Forgejo and PostgreSQL publishers.</summary>
internal static class ProviderHealth
{
    /// <summary>Checks the readiness executable, arguments and timing before the guest starts it.</summary>
    internal static bool Matches(JsonObject service, string[] arguments)
        => service["healthcheck"] is JsonObject { Count: 5 } health
        && health["test"] is JsonArray command
        && command.Select(item => (string?)item).SequenceEqual(arguments, StringComparer.Ordinal)
        && (string?)health["interval"] == "10s" && (string?)health["timeout"] == "5s"
        && (string?)health["retries"] == "10" && (string?)health["start_period"] == "20s";
}
