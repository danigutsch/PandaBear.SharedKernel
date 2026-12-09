using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Expected native document service, including its library identity guard and credential selectors.</summary>
internal static class PaperlessWebContract
{
    private const string Image = "ghcr.io/paperless-ngx/paperless-ngx@sha256:d704e84f88300eb6ab001ab15720a2330ff99169cf9f94d6b8fcc44b63a84c84";
    private const string Marker = "/run/paperless-library";
    private const string Guard = """test -f /run/paperless-library; actual=$$(sha256sum /run/paperless-library); test "$${actual%% *}" = "$$1"; exec /init""";

    /// <summary>Builds the exact native fields of one site-selected archive writer.</summary>
    internal static JsonObject Render(PaperlessService service, InventoryHost host) => new()
    {
        ["image"] = Image,
        ["entrypoint"] = new JsonArray("/bin/sh"),
        ["command"] = new JsonArray("-eu", "-c", Guard, "library-guard", service.Library.MarkerSha256),
        ["environment"] = Environment(service),
        ["depends_on"] = new JsonObject
        {
            [service.Id + "-db"] = new JsonObject { ["condition"] = "service_healthy" },
            [service.Id + "-broker"] = new JsonObject { ["condition"] = "service_healthy" }
        },
        ["expose"] = new JsonArray("8000"),
        ["ports"] = new JsonArray(InventoryComposeInspector.Bind(host, service.Http.Network, service.Http.Port) + ":8000"),
        ["networks"] = new JsonArray("aspire"),
        ["restart"] = "unless-stopped",
        ["stop_grace_period"] = "60s",
        ["healthcheck"] = ComposeResourceContract.Health(["CMD", "curl", "-fsS", "-o", "/dev/null", "http://localhost:8000/accounts/login/"], "20s", "5s", "8", "90s"),
        ["volumes"] = new JsonArray(ComposeResourceContract.Bind(service.StorageRoot + "/data", "/usr/src/paperless/data", false),
            ComposeResourceContract.Bind(service.Library.Root + "/media", "/usr/src/paperless/media", false),
            ComposeResourceContract.Bind(service.Library.Root + "/consume", "/usr/src/paperless/consume", false),
            ComposeResourceContract.Bind(service.Library.Root + "/export", "/usr/src/paperless/export", false),
            ComposeResourceContract.Bind(service.Library.Root + "/.paperless-library", Marker, true))
    };

    private static JsonObject Environment(PaperlessService service)
    {
        var settings = service.Settings;
        var values = new JsonObject
        {
            ["PAPERLESS_DBHOST"] = service.Id + "-db",
            ["PAPERLESS_DBPORT"] = "5432",
            ["PAPERLESS_DBUSER"] = "paperless",
            ["PAPERLESS_DBNAME"] = "paperless",
            ["PAPERLESS_DBPASS"] = Parameter(settings.DatabasePassword),
            ["PAPERLESS_REDIS"] = "redis://" + service.Id + "-broker:6379/0",
            ["PAPERLESS_URL"] = service.ExternalUrl.GetLeftPart(UriPartial.Authority),
            ["PAPERLESS_ADMIN_USER"] = settings.Owner.Username,
            ["PAPERLESS_ADMIN_MAIL"] = settings.Owner.Email.Replace("$", "$$", StringComparison.Ordinal),
            ["PAPERLESS_ADMIN_PASSWORD"] = Parameter(settings.Owner.Password),
            ["PAPERLESS_SECRET_KEY"] = Parameter(settings.SigningKey),
            ["PAPERLESS_CONSUMER_POLLING_INTERVAL"] = settings.Consumer.PollingSeconds.ToString(CultureInfo.InvariantCulture),
            ["PAPERLESS_CONSUMER_STABILITY_DELAY"] = settings.Consumer.StabilitySeconds.ToString(CultureInfo.InvariantCulture),
            ["PAPERLESS_TASK_WORKERS"] = settings.Consumer.Workers.ToString(CultureInfo.InvariantCulture),
            ["PAPERLESS_THREADS_PER_WORKER"] = settings.Consumer.ThreadsPerWorker.ToString(CultureInfo.InvariantCulture),
            ["PAPERLESS_OCR_LANGUAGE"] = string.Join('+', settings.OcrLanguages)
        };
        var additional = settings.OcrLanguages.Except(["eng", "deu", "fra", "ita", "spa", "osd"], StringComparer.Ordinal).ToArray();
        if (additional.Length > 0)
        {
            values["PAPERLESS_OCR_LANGUAGES"] = string.Join(' ', additional);
        }

        if (settings.OidcProviders is { } oidc)
        {
            values["PAPERLESS_APPS"] = "allauth.socialaccount.providers.openid_connect";
            values["PAPERLESS_SOCIALACCOUNT_PROVIDERS"] = Parameter(oidc);
        }

        return values;
    }

    private static string Parameter(ServicePassword binding) => "${" + binding.ComposeVariable + "}";
}
