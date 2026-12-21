namespace Aspire.Hosting.ApplicationModel;

/// <summary>A LiteLLM gateway that offers the models of other servers under one address and one key.</summary>
/// <param name="name">The name of the resource.</param>
/// <param name="key">The secret part of the key. LiteLLM accepts only keys that start with <c>sk-</c>, so that is put before it.</param>
public sealed class LiteLlmResource([ResourceName] string name, ParameterResource key) : ContainerResource(name)
{
    private EndpointReference? _httpEndpoint;

    /// <summary>Gets the endpoint that serves the OpenAI-compatible API. Its base address for clients ends in <c>/v1</c>.</summary>
    public EndpointReference HttpEndpoint => _httpEndpoint ??= new(this, "http");

    /// <summary>Gets the key that every request needs. It also administers the gateway.</summary>
    public ReferenceExpression KeyExpression { get; } = ReferenceExpression.Create($"sk-{key}");

    /// <summary>Gets the models that the gateway offers.</summary>
    internal List<LiteLlmModel> Models { get; } = [];
}
