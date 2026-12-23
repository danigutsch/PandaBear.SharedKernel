using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>
/// The queues of every target. The targets are created on first use, after the host checked the settings at start, and each page view
/// is put on the queue of every target that may get it, so one target's full queue never holds back another. A target that requires
/// consent gets a page view only when the visitor consented to its category; <see cref="IConsentAccessor"/> is resolved only when some
/// target requires consent.
/// </summary>
internal sealed class PageViewQueues(IEnumerable<PageViewTargetRegistration> registrations, IServiceProvider services, IOptions<PageViewOptions> options, PageViewMetrics metrics)
{
    private const string ConsentPackage = "PandaBear.SharedKernel.AspNetCore.Consent";

    private readonly Lazy<(IReadOnlyList<PageViewTargetQueue> All, IConsentAccessor? Consent)> _created = new(() => Create(registrations, services, options.Value.QueueCapacity, metrics));

    /// <summary>Gets the queue of every target.</summary>
    /// <exception cref="InvalidOperationException">
    /// A target has a blank name, two targets have the same name, or a target requires consent and either <c>AddConsent</c> was not
    /// called or no declaration of the privacy catalog requires consent for the target's category.
    /// </exception>
    public IReadOnlyList<PageViewTargetQueue> All => _created.Value.All;

    /// <summary>Gets what tells the consent of a request, or <see langword="null"/> when no target requires consent.</summary>
    /// <exception cref="InvalidOperationException">See <see cref="All"/>.</exception>
    public IConsentAccessor? Consent => _created.Value.Consent;

    /// <summary>
    /// Puts a page view, without waiting, on the queue of every target that requires no consent, and of every target whose required
    /// category <paramref name="consent"/> grants.
    /// </summary>
    /// <param name="pageView">The page view.</param>
    /// <param name="consent">What the visitor consented to, or <see langword="null"/> when it is not known, which grants nothing.</param>
    public void Enqueue(PageView pageView, ConsentState? consent = null)
    {
        foreach (var queue in All)
        {
            if (queue.RequiredConsent is not { } category || consent?.IsGranted(category) == true)
            {
                queue.Enqueue(pageView);
            }
        }
    }

    /// <summary>Closes every queue.</summary>
    public void Close()
    {
        foreach (var queue in All)
        {
            queue.Close();
        }
    }

    private static (IReadOnlyList<PageViewTargetQueue> All, IConsentAccessor? Consent) Create(IEnumerable<PageViewTargetRegistration> registrations, IServiceProvider services, int capacity, PageViewMetrics metrics)
    {
        var queues = registrations.Select(registration => new PageViewTargetQueue(registration.Create(services), capacity, metrics, registration.RequiredConsent)).ToArray();
        if (queues.FirstOrDefault(static queue => string.IsNullOrWhiteSpace(queue.Name)) is { } unnamed)
        {
            throw new InvalidOperationException($"The page-view target {unnamed.Target.GetType().Name} has a blank name; give every target a name.");
        }

        if (queues.GroupBy(static queue => queue.Name, StringComparer.Ordinal).FirstOrDefault(static names => names.Count() > 1) is { } duplicate)
        {
            throw new InvalidOperationException($"Two page-view targets are named {duplicate.Key}; give every target a name of its own.");
        }

        if (queues.FirstOrDefault(static queue => queue.RequiredConsent is not null) is not { } gated)
        {
            return (queues, null);
        }

        var consent = services.GetService<IConsentAccessor>()
            ?? throw new InvalidOperationException(
                $"The page-view target {gated.Name} gets page views only with the visitor's consent; call builder.{nameof(ConsentHostApplicationBuilderExtensions.AddConsent)}() of {ConsentPackage} when you configure the host.");
        var asked = services.GetService<PrivacyCatalog>()?.CategoriesRequiringConsent ?? [];
        if (queues.FirstOrDefault(queue => queue.RequiredConsent is { } category && !asked.Contains(category)) is { } unasked)
        {
            throw new InvalidOperationException(
                $"The page-view target {unasked.Name} requires consent for {unasked.RequiredConsent}, but no declaration of the privacy catalog requires consent for that category, so no visitor is asked; "
                + $"register a {nameof(ProcessingDeclaration)} of that category that requires consent for what the target does.");
        }

        return (queues, consent);
    }
}
