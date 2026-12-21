using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Lets a local Forgejo call other resources of the AppHost when something changes.</summary>
public static class ForgejoWebhookExtensions
{
    private const string AllowedHosts = "FORGEJO__webhook__ALLOWED_HOST_LIST";

    /// <summary>Sends the events of a repository to a resource, also when that resource runs outside a container.</summary>
    /// <param name="builder">The repository.</param>
    /// <param name="endpoint">The endpoint that receives the events.</param>
    /// <param name="path">The path that receives them, starting with one <c>/</c>.</param>
    /// <param name="secret">The secret that signs each delivery in the header <c>X-Hub-Signature-256</c>. Give the receiver the same one.</param>
    /// <param name="events">The events, as the Forgejo API names them, such as <c>issues_only</c> and <c>issue_label</c>. <c>issues</c> includes comments.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> does not start with one <c>/</c>, or <paramref name="events"/> is empty.</exception>
    /// <remarks>
    /// <para>
    /// The repository counts as running once its webhooks are set up, so a receiver can wait for it. Each start replaces the webhook with
    /// the same path, because addresses and secrets change between runs, and leaves the others alone. A publish has no webhooks.
    /// </para>
    /// <para>
    /// Forgejo refuses to call private addresses. This sets <c>[webhook] ALLOWED_HOST_LIST</c> to the hosts of the endpoints given here, on
    /// any port, because Forgejo cannot limit it to one. Webhooks to other servers no longer work unless you set that list yourself
    /// afterwards. Resources outside a container share one host name.
    /// </para>
    /// </remarks>
    public static IResourceBuilder<ForgejoRepositoryResource> WithWebhook(
        this IResourceBuilder<ForgejoRepositoryResource> builder, EndpointReference endpoint, string path, IResourceBuilder<ParameterResource> secret, params string[] events)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(events);
        if (path is not (['/'] or ['/', not '/', ..]))
        {
            throw new ArgumentException("Expected a path that starts with one '/'.", nameof(path));
        }

        if (events.Length == 0)
        {
            throw new ArgumentException("Expected at least one event.", nameof(events));
        }

        var application = builder.ApplicationBuilder;
        if (application.ExecutionContext.IsPublishMode)
        {
            return builder;
        }

        // WHY: the address is asked for in the container network, so Aspire opens a way to a resource that runs outside a container.
        var forgejo = builder.Resource.Forgejo;
        var reachable = new EndpointReference(endpoint.Resource, endpoint.EndpointName, KnownNetworkIdentifiers.DefaultAspireContainerNetwork);
        builder.Resource.Webhooks.Add(new ForgejoWebhook(reachable, path, secret.Resource, [.. events]));
        if (forgejo.WebhookReceivers.Count == 0)
        {
            application.CreateResourceBuilder(forgejo).WithEnvironment(context => context.EnvironmentVariables[AllowedHosts] = Join(forgejo.WebhookReceivers));
        }

        if (!forgejo.WebhookReceivers.Exists(known => known.Resource == reachable.Resource && known.EndpointName == reachable.EndpointName))
        {
            forgejo.WebhookReceivers.Add(reachable);
        }

        return builder;
    }

    // Forgejo compares the list with the host name alone when it connects, so an entry with a port never matches.
    private static ReferenceExpression Join(List<EndpointReference> receivers)
    {
        var list = new ReferenceExpressionBuilder();
        for (var index = 0; index < receivers.Count; index++)
        {
            if (index > 0)
            {
                list.AppendLiteral(",");
            }

            list.Append($"{receivers[index].Property(EndpointProperty.Host)}");
        }

        return list.Build();
    }
}
