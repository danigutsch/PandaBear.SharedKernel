using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>Registers the Google tag and the Meta Pixel, and declares what they do in the privacy catalog when they are active.</summary>
public static class TagServiceCollectionExtensions
{
    /// <summary>
    /// Registers the settings of <see cref="GoogleTag" />. When <see cref="GoogleTagOptions.MeasurementId" /> is set it also declares
    /// the tag in the <see cref="PrivacyCatalog" />: Analytics for Google Analytics, and Marketing for the ads signals when
    /// <see cref="GoogleTagOptions.AdvertisingSignals" /> is on, with Google as an outside-the-EU-and-Brazil processor. Without an id
    /// it declares nothing, so the catalog, and the banner derived from it, ask for nothing. It also registers
    /// <see cref="TagContentSecurityPolicy" />.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">The settings, read when this method runs, for example from configuration.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services" /> or <paramref name="configure" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">A setting is invalid; the message never repeats it.</exception>
    public static IServiceCollection AddGoogleTag(this IServiceCollection services, Action<GoogleTagOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var declared = new GoogleTagOptions();
        configure(declared);
        if (declared.Problem() is { } problem)
        {
            throw new ArgumentException("The Google tag settings are invalid: " + problem, nameof(configure));
        }

        services.AddOptions<GoogleTagOptions>().Configure(configure);
        AddContentSecurityPolicy(services);
        if (declared.IsActive)
        {
            services.AddProcessingDeclaration(TagDeclarations.GoogleAnalytics());
            if (declared.AdvertisingSignals)
            {
                services.AddProcessingDeclaration(TagDeclarations.GoogleAdsSignals());
            }
        }

        return services;
    }

    /// <summary>
    /// Registers the settings of <see cref="MetaPixel" />. When <see cref="MetaPixelOptions.PixelId" /> is set it also declares the
    /// pixel in the <see cref="PrivacyCatalog" /> as Marketing, with Meta as an outside-the-EU-and-Brazil processor. Without an id it
    /// declares nothing. It also registers <see cref="TagContentSecurityPolicy" />.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">The settings, read when this method runs, for example from configuration.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services" /> or <paramref name="configure" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">A setting is invalid; the message never repeats it.</exception>
    public static IServiceCollection AddMetaPixel(this IServiceCollection services, Action<MetaPixelOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var declared = new MetaPixelOptions();
        configure(declared);
        if (declared.Problem() is { } problem)
        {
            throw new ArgumentException("The Meta Pixel settings are invalid: " + problem, nameof(configure));
        }

        services.AddOptions<MetaPixelOptions>().Configure(configure);
        AddContentSecurityPolicy(services);
        if (declared.IsActive)
        {
            services.AddProcessingDeclaration(TagDeclarations.MetaPixel());
        }

        return services;
    }

    private static void AddContentSecurityPolicy(IServiceCollection services) =>
        services.TryAddSingleton(static provider => new TagContentSecurityPolicy(
            provider.GetRequiredService<IOptions<GoogleTagOptions>>().Value,
            provider.GetRequiredService<IOptions<MetaPixelOptions>>().Value));
}
