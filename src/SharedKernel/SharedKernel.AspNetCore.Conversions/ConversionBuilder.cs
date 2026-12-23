using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>
/// Adds the targets that conversion events are sent to; <see cref="ConversionHostApplicationBuilderExtensions.AddConversions"/> returns
/// it. A target extension reads its own setting from <see cref="Configuration"/> and adds its target only when the setting is present.
/// The first target added brings the queues and the background dispatcher; without one there is none of them.
/// </summary>
public sealed class ConversionBuilder
{
    /// <summary>Initializes the builder.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="configuration">The host's configuration.</param>
    internal ConversionBuilder(IServiceCollection services, IConfiguration configuration)
    {
        Services = services;
        Configuration = configuration;
    }

    /// <summary>Gets the host's services.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Gets the host's configuration, which a target extension reads its setting from.</summary>
    public IConfiguration Configuration { get; }

    /// <summary>Adds <typeparamref name="TTarget"/>, resolved from the host's services as a singleton, as a target of every event.</summary>
    /// <typeparam name="TTarget">The target.</typeparam>
    /// <returns>The same builder.</returns>
    /// <remarks>Call it only when the target's setting is present; a target that is added always receives the events its category allows.</remarks>
    public ConversionBuilder AddTarget<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTarget>()
        where TTarget : class, IConversionTarget
    {
        Services.TryAddSingleton<TTarget>();
        return AddTarget(static services => services.GetRequiredService<TTarget>());
    }

    /// <summary>
    /// Adds the target that <paramref name="factory"/> creates as a target of every event. The factory runs once, when the host starts,
    /// after the settings were checked.
    /// </summary>
    /// <param name="factory">Creates the target from the host's services.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <remarks>Call it only when the target's setting is present; a target that is added always receives the events its category allows.</remarks>
    public ConversionBuilder AddTarget(Func<IServiceProvider, IConversionTarget> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        Services.AddSingleton(new ConversionTargetRegistration(factory));
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, ConversionDispatcher>());
        return this;
    }
}
