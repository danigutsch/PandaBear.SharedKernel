using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>One target added through <see cref="PageViewBuilder"/>, created when the page views first need it, after the settings were checked.</summary>
/// <param name="create">Creates the target from the host's services.</param>
/// <param name="requiredConsent">The category a visitor must have consented to before the target gets their page view, or <see langword="null"/> when it gets every page view.</param>
internal sealed class PageViewTargetRegistration(Func<IServiceProvider, IPageViewTarget> create, ConsentCategory? requiredConsent)
{
    /// <summary>Gets the category a visitor must have consented to, or <see langword="null"/> when the target gets every page view.</summary>
    public ConsentCategory? RequiredConsent { get; } = requiredConsent;

    /// <summary>Creates the target.</summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The target.</returns>
    public IPageViewTarget Create(IServiceProvider services) => create(services);
}
