using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.SiteAppHost;

/// <summary>Projects the archive's origin, owner, OCR, processing limits and optional OIDC settings.</summary>
internal static class PaperlessEnvironment
{
    /// <summary>Sets the native environment and the application bootstrap parameter bindings.</summary>
    internal static void Configure(IDistributedApplicationBuilder builder, IResourceBuilder<ContainerResource> web, PaperlessService service)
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
