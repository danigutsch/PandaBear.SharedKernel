using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Docker.Resources.ComposeNodes;
using Aspire.Hosting.Docker.Resources.ServiceNodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Composes the Paperless web, consumer and scheduler process with private PostgreSQL and Redis.</summary>
internal static class PaperlessComposition
{
    /// <summary>Adds the document archives assigned to a selected host.</summary>
    internal static void AddForHost(IDistributedApplicationBuilder builder, IEnumerable<InventoryService> services, IReadOnlyList<InventoryAddress> addresses, bool disposable)
    {
        foreach (var service in services.OfType<PaperlessService>())
        {
            var database = PaperlessDependencies.Database(builder, service, disposable);
            var broker = PaperlessDependencies.Broker(builder, service, disposable);
            var endpoint = broker.GetEndpoint("redis");
            var web = builder.AddContainer(service.Id, "paperless-ngx/paperless-ngx", PaperlessService.NativeVersion).WithImageRegistry("ghcr.io")
                .WithImageSHA256("d704e84f88300eb6ab001ab15720a2330ff99169cf9f94d6b8fcc44b63a84c84")
                .WithHttpEndpoint(port: service.Http.Port, targetPort: 8000, name: "http").WithHttpHealthCheck("/accounts/login/", endpointName: "http")
                .WaitFor(database).WaitFor(broker).WithEnvironment(context =>
                {
                    var env = context.EnvironmentVariables;
                    env["PAPERLESS_DBHOST"] = database.Resource.Host;
                    env["PAPERLESS_DBPORT"] = database.Resource.Port;
                    env["PAPERLESS_DBNAME"] = "paperless";
                    env["PAPERLESS_DBUSER"] = "paperless";
                    env["PAPERLESS_DBPASS"] = database.Resource.PasswordParameter;
                    env["PAPERLESS_REDIS"] = ReferenceExpression.Create($"redis://{endpoint.Property(EndpointProperty.Host)}:{endpoint.Property(EndpointProperty.Port)}/0");
                });
            Configure(builder, web, service);
            PaperlessStorage.Attach(web, service, disposable);
            web.PublishAsDockerComposeService((_, node) =>
            {
                node.Restart = "unless-stopped";
                node.StopGracePeriod = "60s";
                node.Ports.Clear();
                node.Ports.Add(SiteComposition.PublishedEndpoint(addresses, service.Http.Network, service.Http.Port) + ":8000");
                node.DependsOn[database.Resource.Name] = new ServiceDependency { Condition = "service_healthy" };
                node.DependsOn[broker.Resource.Name] = new ServiceDependency { Condition = "service_healthy" };
                node.Healthcheck = new Healthcheck { Test = ["CMD", "curl", "-fsS", "-o", "/dev/null", "http://localhost:8000/accounts/login/"], Interval = "20s", Timeout = "5s", Retries = 8, StartPeriod = "90s" };
            });
        }
    }

    private static void Configure(IDistributedApplicationBuilder builder, IResourceBuilder<ContainerResource> web, PaperlessService service)
    {
        var settings = service.Settings;
        var email = builder.ExecutionContext.IsPublishMode ? settings.Owner.Email.Replace("$", "$$", StringComparison.Ordinal) : settings.Owner.Email;
        web.WithEnvironment("PAPERLESS_URL", service.ExternalUrl.GetLeftPart(UriPartial.Authority))
            .WithEnvironment("PAPERLESS_ADMIN_USER", settings.Owner.Username).WithEnvironment("PAPERLESS_ADMIN_MAIL", email)
            .WithEnvironment("PAPERLESS_ADMIN_PASSWORD", builder.AddParameter(settings.Owner.Password.Parameter, secret: true))
            .WithEnvironment("PAPERLESS_SECRET_KEY", builder.AddParameter(settings.SigningKey.Parameter, secret: true))
            .WithEnvironment("PAPERLESS_CONSUMER_POLLING_INTERVAL", settings.Consumer.PollingSeconds.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("PAPERLESS_CONSUMER_STABILITY_DELAY", settings.Consumer.StabilitySeconds.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("PAPERLESS_TASK_WORKERS", settings.Consumer.Workers.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("PAPERLESS_THREADS_PER_WORKER", settings.Consumer.ThreadsPerWorker.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("PAPERLESS_OCR_LANGUAGE", string.Join('+', settings.OcrLanguages));
        string[] bundled = ["eng", "deu", "fra", "ita", "spa", "osd"];
        var additional = settings.OcrLanguages.Except(bundled, StringComparer.Ordinal).ToArray();
        if (additional.Length > 0)
        {
            web.WithEnvironment("PAPERLESS_OCR_LANGUAGES", string.Join(' ', additional));
        }

        if (settings.OidcProviders is { } oidc)
        {
            web.WithEnvironment("PAPERLESS_APPS", "allauth.socialaccount.providers.openid_connect")
                .WithEnvironment("PAPERLESS_SOCIALACCOUNT_PROVIDERS", builder.AddParameter(oidc.Parameter, secret: true));
        }
    }
}
