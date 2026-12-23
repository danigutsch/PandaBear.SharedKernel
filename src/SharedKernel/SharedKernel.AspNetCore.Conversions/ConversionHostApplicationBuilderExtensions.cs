using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>Registers server-side conversion events and returns the builder that adds their targets.</summary>
public static class ConversionHostApplicationBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="IConversionSender"/>, the settings that every target shares and the queues, and returns the builder that adds
    /// the targets, such as <see cref="Ga4ConversionBuilderExtensions.AddGa4"/>. It needs <c>AddConsent</c> of
    /// <c>PandaBear.SharedKernel.AspNetCore.Consent</c>, whose <c>IConsentAccessor</c> the sender asks. Without a target, the sender
    /// drops every event without a count and no background service exists.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="configure">Further settings, or <see langword="null"/>.</param>
    /// <returns>The builder of the targets.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The settings are checked when the host starts, so an invalid one stops the host with an <see cref="OptionsValidationException"/>
    /// that names the setting. Nothing is read with the reflection-based configuration binder, so the registration is trimming- and
    /// NativeAOT-safe.
    /// </remarks>
    public static ConversionBuilder AddConversions(this IHostApplicationBuilder builder, Action<ConversionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        services.AddOptions<ConversionOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConversionOptions>, ConversionOptionsValidator>());
        services.AddMetrics();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ConversionMetrics>();
        services.TryAddSingleton<ConversionQueues>();
        services.TryAddSingleton<IConversionSender, ConversionSender>();
        return new ConversionBuilder(services, builder.Configuration);
    }
}
