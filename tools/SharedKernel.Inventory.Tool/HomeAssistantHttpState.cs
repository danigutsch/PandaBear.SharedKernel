using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The HTTP configuration that the appliance stores: the confirmed one and a staged trial that reverts unless it is promoted.</summary>
/// <param name="Stable">The configuration that the appliance has confirmed, with its bookkeeping.</param>
/// <param name="Pending">The staged trial, or null when none is waiting.</param>
internal sealed record HomeAssistantHttpState(JsonObject Stable, JsonObject? Pending);
