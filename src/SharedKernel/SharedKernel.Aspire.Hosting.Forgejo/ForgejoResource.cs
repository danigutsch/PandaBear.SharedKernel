namespace Aspire.Hosting.ApplicationModel;

/// <summary>A rootless Forgejo server using an explicitly selected PostgreSQL database.</summary>
/// <param name="name">Aspire resource name.</param>
/// <param name="database">Database holding Forgejo accounts, repository metadata and issues.</param>
public sealed class ForgejoResource([ResourceName] string name, PostgresDatabaseResource database)
    : ContainerResource(name), IResourceWithConnectionString
{
    /// <summary>Gets the database used by this Forgejo server.</summary>
    public PostgresDatabaseResource Database { get; } = database;

    /// <summary>Gets the administrator account that a local run creates, or <see langword="null"/>.</summary>
    public string? AdministratorName { get; internal set; }

    /// <summary>Gets the password of the administrator account, or <see langword="null"/>.</summary>
    public ParameterResource? AdministratorPassword { get; internal set; }

    /// <summary>Gets the endpoints that receive webhooks; the server may call their hosts.</summary>
    internal List<EndpointReference> WebhookReceivers { get; } = [];

    private EndpointReference? _httpEndpoint;

    /// <summary>Gets the HTTP endpoint serving the UI, Git and the Forgejo API.</summary>
    public EndpointReference HttpEndpoint => _httpEndpoint ??= new(this, "http");

    /// <summary>Gets the server base URL as a connection string without credentials.</summary>
    public ReferenceExpression ConnectionStringExpression => ReferenceExpression.Create($"{HttpEndpoint}");
}
