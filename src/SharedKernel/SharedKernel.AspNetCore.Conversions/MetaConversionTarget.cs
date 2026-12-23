using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Sends conversion events to Meta's Conversions API, through the named <c>HttpClient</c> of
/// <see cref="MetaConversionBuilderExtensions.HttpClientName"/>. It needs the Marketing consent, so the visitor's address, browser and
/// Pixel cookies are only ever sent with it. Events share requests of at most 1000 events.
/// </summary>
/// <param name="name">The name of the target: its connection name.</param>
/// <param name="connection">The dataset id and access token.</param>
/// <param name="graphApiVersion">The Graph API version of the address.</param>
/// <param name="httpClientFactory">The factory of the named client.</param>
internal sealed class MetaConversionTarget(string name, MetaConnection connection, string graphApiVersion, IHttpClientFactory httpClientFactory) : IConversionTarget
{
    private const int MaximumEvents = 1000;

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public ConsentCategory Category => ConsentCategory.Marketing;

    /// <summary>Creates the target of <paramref name="connectionName"/> from its checked settings.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="connectionName">The connection name.</param>
    /// <returns>The target.</returns>
    /// <exception cref="OptionsValidationException">The connection string or the settings are invalid.</exception>
    public static MetaConversionTarget Create(IServiceProvider services, string connectionName)
    {
        var options = services.GetRequiredService<IOptionsMonitor<MetaConversionTargetOptions>>().Get(connectionName);
        var connection = MetaConnection.Parse(options.ConnectionString)
            ?? throw new OptionsValidationException(connectionName, typeof(MetaConversionTargetOptions), [$"ConnectionStrings:{connectionName} is not a Meta Conversions API connection string."]);
        return new MetaConversionTarget(connectionName, connection, options.GraphApiVersion, services.GetRequiredService<IHttpClientFactory>());
    }

    /// <inheritdoc />
    public bool CanSend(ConversionDelivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        return delivery.Fbp is not null
            || delivery.Fbc is not null
            || delivery.Event.HashedEmail is not null
            || delivery.Event.HashedPhone is not null
            || (delivery.ClientIp is not null && delivery.UserAgent is not null);
    }

    /// <inheritdoc />
    /// <exception cref="HttpRequestException">Meta answered with a status other than success, or the request failed.</exception>
    public async Task Send(IReadOnlyList<ConversionDelivery> deliveries, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(deliveries);

        foreach (var chunk in deliveries.Where(delivery => delivery.MarketingGranted && CanSend(delivery)).Chunk(MaximumEvents))
        {
            using var message = MetaMessage.Create(graphApiVersion, connection, chunk);
            using var client = httpClientFactory.CreateClient(MetaConversionBuilderExtensions.HttpClientName);
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
    }
}
