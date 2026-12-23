using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>
/// Adds the targets that page views are sent to; <see cref="PageViewHostApplicationBuilderExtensions.AddPageViews"/> returns it. Like the
/// OTLP exporter of the service defaults, which exists only when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set, a target extension reads its
/// own setting from <see cref="Configuration"/> and adds its target only when the setting is present. The first target added brings the
/// capture, the queues and the background dispatcher; without one there is none of them.
/// </summary>
public sealed class PageViewBuilder
{
    /// <summary>Initializes the builder.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="configuration">The host's configuration.</param>
    internal PageViewBuilder(IServiceCollection services, IConfiguration configuration)
    {
        Services = services;
        Configuration = configuration;
    }

    /// <summary>Gets the host's services.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Gets the host's configuration, which a target extension reads its setting from.</summary>
    public IConfiguration Configuration { get; }

    /// <summary>Adds <typeparamref name="TTarget"/>, resolved from the host's services as a singleton, as a target of every page view.</summary>
    /// <typeparam name="TTarget">The target.</typeparam>
    /// <returns>The same builder.</returns>
    /// <remarks>Call it only when the target's setting is present; a target that is added always receives page views.</remarks>
    public PageViewBuilder AddTarget<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTarget>()
        where TTarget : class, IPageViewTarget
    {
        Services.TryAddSingleton<TTarget>();
        return Add(static services => services.GetRequiredService<TTarget>(), requiredConsent: null);
    }

    /// <summary>
    /// Adds <typeparamref name="TTarget"/>, resolved from the host's services as a singleton, as a target of the page views of visitors
    /// who consented to <paramref name="requiredConsent"/>.
    /// </summary>
    /// <typeparam name="TTarget">The target.</typeparam>
    /// <param name="requiredConsent">The category a visitor must have consented to before the target gets their page view.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requiredConsent"/> is not a defined category.</exception>
    /// <exception cref="ArgumentException"><paramref name="requiredConsent"/> is <see cref="ConsentCategory.StrictlyNecessary"/>.</exception>
    /// <remarks>See <see cref="AddTarget(Func{IServiceProvider, IPageViewTarget}, ConsentCategory)"/>.</remarks>
    public PageViewBuilder AddTarget<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TTarget>(ConsentCategory requiredConsent)
        where TTarget : class, IPageViewTarget
    {
        Services.TryAddSingleton<TTarget>();
        return AddTarget(static services => services.GetRequiredService<TTarget>(), requiredConsent);
    }

    /// <summary>
    /// Adds the target that <paramref name="factory"/> creates as a target of every page view. The factory runs once, when the host
    /// starts, after the settings were checked.
    /// </summary>
    /// <param name="factory">Creates the target from the host's services.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <remarks>Call it only when the target's setting is present; a target that is added always receives page views.</remarks>
    public PageViewBuilder AddTarget(Func<IServiceProvider, IPageViewTarget> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        return Add(factory, requiredConsent: null);
    }

    /// <summary>
    /// Adds the target that <paramref name="factory"/> creates as a target of the page views of visitors who consented to
    /// <paramref name="requiredConsent"/>. The factory runs once, when the host starts, after the settings were checked.
    /// </summary>
    /// <param name="factory">Creates the target from the host's services.</param>
    /// <param name="requiredConsent">The category a visitor must have consented to before the target gets their page view.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="requiredConsent"/> is not a defined category.</exception>
    /// <exception cref="ArgumentException"><paramref name="requiredConsent"/> is <see cref="ConsentCategory.StrictlyNecessary"/>.</exception>
    /// <remarks>
    /// The page view of a visitor without that consent is not put on this target's queue and is not counted as dropped; every other
    /// target still gets it. The consent comes from <c>IConsentAccessor</c> of <c>PandaBear.SharedKernel.AspNetCore.Consent</c>, so the
    /// host must call <c>builder.AddConsent()</c>: without it the host stops at start with an <see cref="InvalidOperationException"/>
    /// that says so. Register a <see cref="ProcessingDeclaration"/> of the category that requires consent for what the target does:
    /// when no declaration of the catalog requires consent for the category, no visitor is asked for it, and the host stops at start
    /// with an <see cref="InvalidOperationException"/> that names the target and the category.
    /// <see cref="ConsentCategory.StrictlyNecessary"/> never needs consent, so it cannot be required. Call it only when the target's
    /// setting is present.
    /// </remarks>
    public PageViewBuilder AddTarget(Func<IServiceProvider, IPageViewTarget> factory, ConsentCategory requiredConsent)
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (!Enum.IsDefined(requiredConsent))
        {
            throw new ArgumentOutOfRangeException(nameof(requiredConsent), "The category is not a defined value.");
        }

        if (requiredConsent == ConsentCategory.StrictlyNecessary)
        {
            throw new ArgumentException("A strictly necessary category never needs consent, so a target cannot wait for it; add the target without a category, or name the category it needs consent for.", nameof(requiredConsent));
        }

        return Add(factory, requiredConsent);
    }

    private PageViewBuilder Add(Func<IServiceProvider, IPageViewTarget> factory, ConsentCategory? requiredConsent)
    {
        Services.AddSingleton(new PageViewTargetRegistration(factory, requiredConsent));
        Services.AddMetrics();
        Services.TryAddSingleton(TimeProvider.System);
        Services.TryAddSingleton<PageViewMetrics>();
        Services.TryAddSingleton<PageViewQueues>();
        Services.TryAddSingleton<PageViewRecorder>();
        Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PageViewDispatcher>());
        return this;
    }
}
