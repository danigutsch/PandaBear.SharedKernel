using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Registers consent for the application's privacy catalog.</summary>
public static class ConsentHostApplicationBuilderExtensions
{
    /// <summary>The feature name under which the consent cookie is declared in the privacy catalog.</summary>
    public const string FeatureName = "Consent";

    /// <summary>
    /// Registers the consent cookie, the accept, reject and save endpoints, the cookie audit and <see cref="IConsentAccessor"/>. The
    /// consent cookie is declared in the <see cref="PrivacyCatalog"/> as a strictly necessary first-party cookie, and the antiforgery
    /// cookie that the endpoints need is declared with it.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="configure">Further settings, or <see langword="null"/>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The settings are checked when the host starts, so an invalid one stops the host with an <see cref="OptionsValidationException"/>
    /// that names the setting. Nothing is read with the reflection-based configuration binder, so the registration is trimming- and
    /// NativeAOT-safe.
    /// </remarks>
    public static IHostApplicationBuilder AddConsent(this IHostApplicationBuilder builder, Action<ConsentOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        var declared = new ConsentOptions();
        configure?.Invoke(declared);
        services.AddProcessingDeclaration(ConsentDeclarations.Consent(declared));
        services.AddProcessingDeclaration(AntiforgeryCookieDeclaration.Create());

        services.AddOptions<ConsentOptions>().ValidateOnStart();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConsentOptions>, ConsentOptionsValidator>());
        services.AddAntiforgery();
        services.AddMetrics();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ConsentMetrics>();
        services.TryAddSingleton<IConsentAccessor, ConsentAccessor>();
        services.TryAddSingleton<CookieAudit>();
        services.TryAddSingleton<ConsentRecorder>();
        services.TryAddSingleton<ConsentRegistered>();
        return builder;
    }
}
