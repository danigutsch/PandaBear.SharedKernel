#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Globalization;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Composes a Forgejo service, its database connection and optional storage and SSH exposure.</summary>
public static class ForgejoResourceExtensions
{
    private const string Protocol = "FORGEJO__server__PROTOCOL";

    /// <summary>Adds a rootless Forgejo service with a readiness check and waits for the supplied database.</summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="name">Resource name.</param>
    /// <param name="database">PostgreSQL database to use. The caller configures its storage and image.</param>
    /// <returns>The Forgejo resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="database"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    /// <remarks>
    /// <para>
    /// A local run serves HTTPS on the <c>http</c> endpoint when the resource has a certificate: the trusted development certificate by
    /// default, or the one given with <c>WithHttpsCertificate</c>. Without one, or after <c>WithoutHttpsCertificate</c>, it serves HTTP.
    /// The server cannot open a key that is protected by a password. Clone URLs use the address of the endpoint on this machine.
    /// </para>
    /// <para>A publish serves HTTP, for a proxy that terminates TLS, and leaves <c>FORGEJO__server__ROOT_URL</c> to the caller.</para>
    /// </remarks>
    public static IResourceBuilder<ForgejoResource> AddForgejo(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        IResourceBuilder<PostgresDatabaseResource> database)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(database);

        var server = database.Resource.Parent;
        var forgejo = builder.AddResource(new ForgejoResource(name, database.Resource))
            .WithImage("forgejo/forgejo", "17.0.1-rootless")
            .WithImageRegistry("codeberg.org")
            .WithImageSHA256("5ef02fbcf22beef56b8c844952ffad58cfe177b6f98e46e6abb5df90b88dc8d3")
            .WithHttpEndpoint(targetPort: 3000, name: "http")
            .WithEnvironment(context =>
            {
                var env = context.EnvironmentVariables;
                env["FORGEJO__database__DB_TYPE"] = "postgres";
                env["FORGEJO__database__HOST"] = ReferenceExpression.Create($"{server.Host}:{server.Port}");
                env["FORGEJO__database__NAME"] = database.Resource.DatabaseName;
                env["FORGEJO__database__USER"] = server.UserNameReference;
                env["FORGEJO__database__PASSWD"] = server.PasswordParameter;
                env["FORGEJO__security__INSTALL_LOCK"] = "true";
                env["FORGEJO__service__DISABLE_REGISTRATION"] = "true";
                env["FORGEJO__server__DISABLE_SSH"] = "true";
            })
            .WithHttpHealthCheck("/api/healthz", endpointName: "http")
            .WaitFor(database);
        return builder.ExecutionContext.IsRunMode ? forgejo.WithLocalAddress() : forgejo;
    }

    /// <summary>Persists repositories and other local data, plus the instance configuration containing its signing secrets.</summary>
    /// <param name="builder">The Forgejo resource builder.</param>
    /// <param name="dataVolume">Name of the volume for repository data.</param>
    /// <param name="configVolume">Name of a separate volume for the server configuration.</param>
    /// <returns>The configured Forgejo resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentException">A volume name is blank or the names are identical.</exception>
    public static IResourceBuilder<ForgejoResource> WithDataVolumes(
        this IResourceBuilder<ForgejoResource> builder, string dataVolume, string configVolume)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataVolume);
        ArgumentException.ThrowIfNullOrWhiteSpace(configVolume);
        if (StringComparer.Ordinal.Equals(dataVolume, configVolume))
        {
            throw new ArgumentException("The data and configuration volumes must have distinct names.", nameof(configVolume));
        }

        return builder.WithVolume(dataVolume, "/var/lib/gitea").WithVolume(configVolume, "/etc/gitea");
    }

    /// <summary>Exposes Git over SSH and advertises the address that clients use in clone URLs.</summary>
    /// <param name="builder">The Forgejo resource builder.</param>
    /// <param name="host">DNS name or IP address advertised to clients.</param>
    /// <param name="port">Host port to publish and advertise.</param>
    /// <returns>The configured Forgejo resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="host"/> is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="port"/> is outside the TCP port range.</exception>
    public static IResourceBuilder<ForgejoResource> WithSshEndpoint(this IResourceBuilder<ForgejoResource> builder, string host, int port)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            throw new ArgumentException("Expected a DNS name or IP address.", nameof(host));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        return builder.WithEndpoint(port: port, targetPort: 2222, scheme: "tcp", name: "ssh")
            .WithEnvironment("FORGEJO__server__DISABLE_SSH", "false")
            .WithEnvironment("FORGEJO__server__SSH_DOMAIN", host)
            .WithEnvironment("FORGEJO__server__SSH_PORT", port.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("FORGEJO__server__SSH_LISTEN_PORT", "2222");
    }

    private static IResourceBuilder<ForgejoResource> WithLocalAddress(this IResourceBuilder<ForgejoResource> builder)
    {
        var resource = builder.Resource;

        // WHY: The server writes its settings to the configuration volume, so a run without a certificate must say HTTP explicitly.
        return builder
            .WithEnvironment(Protocol, "http")
            .WithEnvironment(context => context.EnvironmentVariables["FORGEJO__server__ROOT_URL"] =
                new EndpointReference(resource, "http", KnownNetworkIdentifiers.LocalhostNetwork))
            .WithHttpsCertificateConfiguration(context =>
            {
                if (context.Password is not null)
                {
                    throw new InvalidOperationException($"Forgejo resource '{resource.Name}' cannot use a certificate key that is protected by a password.");
                }

                context.EnvironmentVariables[Protocol] = "https";
                context.EnvironmentVariables["FORGEJO__server__CERT_FILE"] = context.CertificatePath;
                context.EnvironmentVariables["FORGEJO__server__KEY_FILE"] = context.KeyPath;
                return Task.CompletedTask;
            })
            .SubscribeHttpsEndpointsUpdate(_ => builder.WithEndpoint("http", static endpoint => endpoint.UriScheme = "https"));
    }
}
