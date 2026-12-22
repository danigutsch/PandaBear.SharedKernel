#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Adds a LiteLLM gateway to an AppHost.</summary>
public static class LiteLlmResourceExtensions
{
    // LiteLLM reads lists of prices, headers, presets and news from GitHub at the start unless each is told to use the copy in the image.
    private static readonly string[] _localCopies =
    [
        "LITELLM_LOCAL_MODEL_COST_MAP", "LITELLM_LOCAL_ANTHROPIC_BETA_HEADERS", "LITELLM_LOCAL_AUTOROUTER_PRESETS", "LITELLM_LOCAL_BLOG_POSTS",
    ];

    /// <summary>Adds a gateway without a database, so it has one key and keeps neither requests nor costs.</summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="name">The name of the resource.</param>
    /// <param name="key">The secret part of the key, or <see langword="null"/> to generate one.</param>
    /// <returns>The resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    /// <remarks>
    /// A local run serves HTTPS on the <c>http</c> endpoint when the resource has a certificate: the trusted development certificate by
    /// default, or the one given with <c>WithHttpsCertificate</c>. Without one, or after <c>WithoutHttpsCertificate</c>, it serves HTTP.
    /// The server cannot open a key that is protected by a password. A publish serves HTTP, for a proxy that terminates TLS.
    /// </remarks>
    public static IResourceBuilder<LiteLlmResource> AddLiteLlm(
        this IDistributedApplicationBuilder builder, [ResourceName] string name, IResourceBuilder<ParameterResource>? key = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var resource = new LiteLlmResource(name, key?.Resource ?? ParameterResourceBuilderExtensions.CreateDefaultPasswordParameter(builder, $"{name}-key", special: false));
        var gateway = builder.AddResource(resource)
            .WithImage(LiteLlmContainerImageTags.Image, LiteLlmContainerImageTags.Tag)
            .WithImageRegistry(LiteLlmContainerImageTags.Registry)
            .WithImageSHA256(LiteLlmContainerImageTags.Digest)
            .WithHttpEndpoint(targetPort: 4000, name: "http")
            .WithContainerFiles(
                LiteLlmConfigurationFile.Directory,
                (_, _) => Task.FromResult<IEnumerable<ContainerFileSystemItem>>(
                    [new ContainerFile { Name = LiteLlmConfigurationFile.Name, Contents = LiteLlmConfigurationFile.Create(resource) }]))
            .WithArgs("--config", $"{LiteLlmConfigurationFile.Directory}/{LiteLlmConfigurationFile.Name}")
            .WithEnvironment(context => Configure(resource, context.EnvironmentVariables))
            .WithHttpHealthCheck("/health/liveliness", endpointName: "http");
        return builder.ExecutionContext.IsRunMode ? gateway.WithLocalCertificates() : gateway;
    }

    /// <summary>Offers a model of a server with an OpenAI-compatible API. Requests in the format of the Responses API stay in that format.</summary>
    /// <param name="builder">The gateway.</param>
    /// <param name="name">The name that clients use.</param>
    /// <param name="address">The base address of the server, usually with <c>/v1</c> at its end.</param>
    /// <param name="serverName">The name that the server uses for the model, or <see langword="null"/> when it is the same.</param>
    /// <param name="key">The key of the server, or <see langword="null"/> when it needs none.</param>
    /// <returns>The resource builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="address"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank, or the gateway has a model with this name.</exception>
    /// <remarks>LiteLLM drops the fields of a request that it does not know, without an error. That includes what a server offers beyond the API, such as a choice of data retention.</remarks>
    public static IResourceBuilder<LiteLlmResource> WithModel(
        this IResourceBuilder<LiteLlmResource> builder,
        string name,
        ReferenceExpression address,
        string? serverName = null,
        IResourceBuilder<ParameterResource>? key = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(address);

        // WHY: LiteLLM spreads the requests over models with the same name, so one of them would answer by chance.
        var models = builder.Resource.Models;
        if (models.Exists(model => model.Name == name))
        {
            throw new ArgumentException($"The gateway '{builder.Resource.Name}' has a model named '{name}' already.", nameof(name));
        }

        models.Add(new LiteLlmModel(name, address, serverName ?? name, key?.Resource));
        return builder;
    }

    private static void Configure(LiteLlmResource resource, Dictionary<string, object> variables)
    {
        variables[LiteLlmConfigurationFile.KeyVariable] = resource.KeyExpression;
        variables["LITELLM_TELEMETRY_DISABLED"] = "true";
        foreach (var name in _localCopies)
        {
            variables[name] = "True";
        }

        foreach (var (index, model) in resource.Models.Index())
        {
            variables[LiteLlmConfigurationFile.AddressVariable(index + 1)] = model.Address;
            if (model.Key is { } key)
            {
                variables[LiteLlmConfigurationFile.ModelKeyVariable(index + 1)] = key;
            }
        }
    }

    private static IResourceBuilder<LiteLlmResource> WithLocalCertificates(this IResourceBuilder<LiteLlmResource> builder) => builder
        .WithCertificateTrustScope(CertificateTrustScope.System)
        .WithHttpsCertificateConfiguration(context =>
        {
            if (context.Password is not null)
            {
                throw new InvalidOperationException($"LiteLLM resource '{context.Resource.Name}' cannot use a certificate key that is protected by a password.");
            }

            context.EnvironmentVariables["SSL_CERTFILE_PATH"] = context.CertificatePath;
            context.EnvironmentVariables["SSL_KEYFILE_PATH"] = context.KeyPath;
            return Task.CompletedTask;
        })
        .SubscribeHttpsEndpointsUpdate(_ => builder.WithEndpoint("http", static endpoint => endpoint.UriScheme = "https"));
}
