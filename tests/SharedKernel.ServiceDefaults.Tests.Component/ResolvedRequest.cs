using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.ServiceDefaults.Tests.Component;

/// <summary>
/// Sends one request to the service <c>catalog</c>, which has an HTTP and optionally an HTTPS endpoint in configuration, through a
/// client of an application with the service defaults, and reports the address the request left for.
/// </summary>
internal static class ResolvedRequest
{
    /// <summary>The configured HTTP endpoint of the service.</summary>
    internal const string HttpEndpoint = "http://10.0.0.5:8080";

    /// <summary>The configured HTTPS endpoint of the service.</summary>
    internal const string HttpsEndpoint = "https://10.0.0.5:8443";

    private const string ClientName = "catalog-client";

    /// <summary>Sends the request and returns the scheme, host and port it was sent to.</summary>
    /// <param name="environment">The host environment name.</param>
    /// <param name="address">The client base address, such as <c>https+http://catalog</c>.</param>
    /// <param name="hasHttpsEndpoint">Whether the service has an HTTPS endpoint besides its HTTP endpoint.</param>
    /// <param name="settings">More configuration values.</param>
    /// <param name="configure">Changes the service defaults settings.</param>
    /// <returns>The address the request was sent to.</returns>
    internal static async Task<string> Send(
        string environment,
        string address,
        bool hasHttpsEndpoint,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<ServiceDefaultsOptions>? configure = null)
    {
        using var handler = new AddressRecordingHandler();
        var configuration = new Dictionary<string, string?>(settings ?? new Dictionary<string, string?>())
        {
            ["Services:catalog:http:0"] = HttpEndpoint,
        };
        if (hasHttpsEndpoint)
        {
            configuration["Services:catalog:https:0"] = HttpsEndpoint;
        }

        await using var app = DefaultsApplication.Build(
            environment,
            options =>
            {
                options.AddResilience = false;
                configure?.Invoke(options);
            },
            builder => builder.Services.AddHttpClient(ClientName, client => client.BaseAddress = new Uri(address))
                .ConfigurePrimaryHttpMessageHandler(() => handler),
            configuration);
        using var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        using var response = await client.GetAsync(new Uri("/tours", UriKind.Relative), TestContext.Current.CancellationToken);
        return handler.SentTo?.GetLeftPart(UriPartial.Authority) ?? string.Empty;
    }
}
