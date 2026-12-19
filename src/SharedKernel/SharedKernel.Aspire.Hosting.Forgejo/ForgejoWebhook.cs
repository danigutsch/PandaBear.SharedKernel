using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>A webhook that a repository sends to a resource of the AppHost.</summary>
/// <param name="Endpoint">The endpoint of the resource, as the container of the server reaches it.</param>
/// <param name="Path">The path of the address, starting with <c>/</c>. It identifies the webhook, because the rest changes between runs.</param>
/// <param name="Secret">The secret that signs each delivery.</param>
/// <param name="Events">The events, as the Forgejo API names them.</param>
internal sealed record ForgejoWebhook(EndpointReference Endpoint, string Path, ParameterResource Secret, IReadOnlyList<string> Events);
