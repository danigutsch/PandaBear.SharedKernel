using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Provides extension methods for adding a local Keycloak identity provider to the application model.</summary>
public static class KeycloakResourceExtensions
{
    /// <summary>The directory in the container from which Keycloak imports realms with <c>--import-realm</c>.</summary>
    public const string RealmImportDirectory = "/opt/keycloak/data/import";

    private const int HttpPort = 8080;
    private const string BootstrapAdminUsername = "admin";
    private const string BootstrapAdminUsernameVariable = "KC_BOOTSTRAP_ADMIN_USERNAME";
    private const string BootstrapAdminPasswordVariable = "KC_BOOTSTRAP_ADMIN_PASSWORD";

    /// <summary>Adds a Keycloak container in development mode that imports the realm files of a directory.</summary>
    /// <param name="builder">The <see cref="IDistributedApplicationBuilder"/>.</param>
    /// <param name="name">The name of the resource.</param>
    /// <param name="realm">The name of the realm that the import files define.</param>
    /// <param name="realmImportDirectory">The host directory with the realm JSON files, mounted read-only into the container.</param>
    /// <returns>A reference to the <see cref="IResourceBuilder{T}"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/>, <paramref name="realm"/> or <paramref name="realmImportDirectory"/> is blank, or <paramref name="realm"/> is not
    /// made of letters, digits, <c>-</c>, <c>_</c> and <c>.</c>.
    /// </exception>
    /// <remarks>
    /// <para>
    /// The bootstrap administrator is <c>admin</c> with the generated, persisted secret parameter <c>{name}-admin-password</c>. The realm files
    /// own their clients and users: a value that a realm file substitutes with <c>${NAME}</c> is passed to the container with
    /// <c>WithEnvironment</c> on the returned builder, and a secret is a parameter, so the realm file never holds it. The container runs
    /// <c>start-dev --import-realm</c>, which is for a local run, never a deployment, and its data lives and dies with the container.
    /// </para>
    /// <para>
    /// This resource includes a built-in health check of the realm's <c>/.well-known/openid-configuration</c>. When this resource is
    /// referenced as a dependency using the
    /// <see cref="ResourceBuilderExtensions.WaitFor{T}(IResourceBuilder{T}, IResourceBuilder{IResource})"/> extension method then the
    /// dependent resource will wait until the realm is imported and served. This version of the package uses the
    /// <inheritdoc cref="KeycloakContainerImageTags.Image"/> container image from <inheritdoc cref="KeycloakContainerImageTags.Registry"/>,
    /// pinned by digest to its <inheritdoc cref="KeycloakContainerImageTags.Tag"/> tag.
    /// </para>
    /// </remarks>
    public static IResourceBuilder<KeycloakResource> AddKeycloak(
        this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        string realm,
        string realmImportDirectory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(realm);
        ArgumentException.ThrowIfNullOrWhiteSpace(realmImportDirectory);
        if (!realm.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
        {
            throw new ArgumentException("A realm name is made of letters, digits, '-', '_' and '.'.", nameof(realm));
        }

        var adminPassword = builder.AddGeneratedSecret($"{name}-admin-password");
        return builder.AddResource(new KeycloakResource(name, realm, adminPassword.Resource))
            .WithImage(KeycloakContainerImageTags.Image, KeycloakContainerImageTags.Tag)
            .WithImageRegistry(KeycloakContainerImageTags.Registry)
            .WithImageSHA256(KeycloakContainerImageTags.Digest)
            .WithHttpEndpoint(targetPort: HttpPort, name: KeycloakResource.HttpEndpointName)
            .WithExternalHttpEndpoints()
            .WithBindMount(realmImportDirectory, RealmImportDirectory, isReadOnly: true)
            .WithEnvironment(BootstrapAdminUsernameVariable, BootstrapAdminUsername)
            .WithEnvironment(BootstrapAdminPasswordVariable, adminPassword)
            .WithHttpHealthCheck($"/realms/{realm}/.well-known/openid-configuration")
            .WithArgs("start-dev", "--import-realm");
    }
}
