namespace Aspire.Hosting.ApplicationModel;

/// <summary>A resource that represents a local Keycloak identity provider container.</summary>
/// <param name="name">The name of the resource.</param>
/// <param name="realm">The realm that the import files define, whose discovery document is the health check.</param>
/// <param name="adminPasswordParameter">The parameter that contains the bootstrap administrator password.</param>
public sealed class KeycloakResource(
    [ResourceName] string name,
    string realm,
    ParameterResource adminPasswordParameter) : ContainerResource(name), IResourceWithServiceDiscovery
{
    /// <summary>The name of the HTTP endpoint.</summary>
    public const string HttpEndpointName = "http";

    private EndpointReference? _httpEndpoint;

    /// <summary>Gets the realm that the import files define.</summary>
    public string Realm { get; } = realm;

    /// <summary>Gets the parameter that contains the bootstrap administrator password.</summary>
    public ParameterResource AdminPasswordParameter { get; } = adminPasswordParameter;

    /// <summary>Gets the HTTP endpoint of the identity provider.</summary>
    public EndpointReference HttpEndpoint => _httpEndpoint ??= new EndpointReference(this, HttpEndpointName);

    /// <summary>Gets the issuer address of the realm, <c>{http endpoint}/realms/{realm}</c>.</summary>
    public ReferenceExpression Authority => ReferenceExpression.Create($"{HttpEndpoint.Property(EndpointProperty.Url)}/realms/{Realm}");
}
