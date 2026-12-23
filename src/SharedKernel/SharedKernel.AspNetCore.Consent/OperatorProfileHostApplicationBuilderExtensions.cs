using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Registers the operator profile that a privacy notice is rendered from.</summary>
public static class OperatorProfileHostApplicationBuilderExtensions
{
    /// <summary>
    /// Registers the <see cref="OperatorProfile"/> singleton, read from the <see cref="OperatorProfile.SectionName"/> section of the
    /// configuration and checked when the host starts. An invalid value stops the host in every environment. A missing required value
    /// stops it outside Development; in Development the notice shows a marker in its place. A second call changes nothing.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The host stops with an <see cref="OptionsValidationException"/> that names every wrong setting and repeats no value. Nothing is
    /// read with the reflection-based configuration binder, so the registration is trimming- and NativeAOT-safe.
    /// </remarks>
    public static IHostApplicationBuilder AddOperatorProfile(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var services = builder.Services;
        if (services.Any(static descriptor => descriptor.ServiceType == typeof(OperatorProfile)))
        {
            return builder;
        }

        var section = builder.Configuration.GetSection(OperatorProfile.SectionName);
        services.AddOptions<OperatorProfile>()
            .Configure(profile => OperatorProfileSettings.Read(section, profile))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<OperatorProfile>, OperatorProfileValidator>());
        services.AddSingleton(static provider => provider.GetRequiredService<IOptions<OperatorProfile>>().Value);
        return builder;
    }
}
