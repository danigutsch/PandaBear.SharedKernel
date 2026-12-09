using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The answers that the startup wizard needs besides the administrator.</summary>
/// <param name="Configuration">The body of the <c>/Startup/Configuration</c> step: server name, language and metadata defaults.</param>
/// <param name="RemoteAccess">The body of the <c>/Startup/RemoteAccess</c> step.</param>
internal sealed record JellyfinWizard(JsonObject Configuration, JsonObject RemoteAccess);
