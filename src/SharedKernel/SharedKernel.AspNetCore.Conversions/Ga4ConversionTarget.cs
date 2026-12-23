using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Sends conversion events to the Google Analytics 4 Measurement Protocol, through the named <c>HttpClient</c> of
/// <see cref="Ga4ConversionBuilderExtensions.HttpClientName"/>. The <c>client_id</c> is the one the Google tag keeps in the visitor's
/// <c>_ga</c> cookie, so an event without it, or without Analytics consent, is not sent. Events of one browser with the same user data
/// share a request of at most 25 events.
/// </summary>
/// <param name="name">The name of the target: its connection name.</param>
/// <param name="connection">The measurement id and API secret.</param>
/// <param name="endpoint">The collection address.</param>
/// <param name="httpClientFactory">The factory of the named client.</param>
internal sealed class Ga4ConversionTarget(string name, Ga4Connection connection, Uri endpoint, IHttpClientFactory httpClientFactory) : IConversionTarget
{
    private const string ValidationPath = "/debug/mp/collect";

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public ConsentCategory Category => ConsentCategory.Analytics;

    /// <summary>Creates the target of <paramref name="connectionName"/> from its checked settings.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="connectionName">The connection name.</param>
    /// <returns>The target.</returns>
    /// <exception cref="OptionsValidationException">The connection string or the settings are invalid.</exception>
    public static Ga4ConversionTarget Create(IServiceProvider services, string connectionName)
    {
        var options = services.GetRequiredService<IOptionsMonitor<Ga4ConversionTargetOptions>>().Get(connectionName);
        var connection = Ga4Connection.Parse(options.ConnectionString)
            ?? throw new OptionsValidationException(connectionName, typeof(Ga4ConversionTargetOptions), [$"ConnectionStrings:{connectionName} is not a Google Analytics 4 connection string."]);
        var endpoint = options.UseValidationServer ? new UriBuilder(options.Endpoint) { Path = ValidationPath }.Uri : options.Endpoint;
        return new Ga4ConversionTarget(connectionName, connection, endpoint, services.GetRequiredService<IHttpClientFactory>());
    }

    /// <inheritdoc />
    public bool CanSend(ConversionDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        return Ga4ClientId.Of(delivery.GaCookie) is not null;
    }

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">Google answered with a status other than success, or the request failed.</exception>
    public async Task Send(IReadOnlyList<ConversionDelivery> deliveries, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(deliveries);

        foreach (var request in Ga4Requests.Of(deliveries))
        {
            using var message = Ga4Message.Create(endpoint, connection, request);
            using var client = httpClientFactory.CreateClient(Ga4ConversionBuilderExtensions.HttpClientName);
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
    }
}
