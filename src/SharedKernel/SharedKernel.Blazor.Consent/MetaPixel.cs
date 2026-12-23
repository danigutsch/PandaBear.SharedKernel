using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The Meta Pixel with consent. On every page it writes <c>fbq('consent','revoke')</c> before <c>fbq('init')</c>. Only when the visitor
/// has consented to <see cref="ConsentCategory.Marketing" /> does it then write <c>fbq('consent','grant')</c>, the <c>PageView</c> event
/// and the script element that loads <c>fbevents.js</c> from <c>connect.facebook.net</c>; without consent no Meta script is loaded. It
/// renders nothing when <see cref="MetaPixelOptions.PixelId" /> is not set. Place it in the page's <c>head</c>.
/// </summary>
/// <remarks>
/// Render it with static server rendering: it needs the cascading <see cref="HttpContext" />. Its markup follows the visitor's consent, so
/// it calls <see cref="ConsentResponseExtensions.VaryByConsent" /> and the page is never marked for shared caches.
/// </remarks>
public sealed class MetaPixel : ComponentBase
{
    [CascadingParameter]
    private HttpContext? Context { get; set; }

    [Inject]
    private IConsentAccessor Accessor { get; set; } = null!;

    [Inject]
    private IOptions<MetaPixelOptions> Options { get; set; } = null!;

    /// <summary>
    /// Gets or sets the id of the page view, written as <c>eventID</c> of the <c>PageView</c> event so that Meta can discard the same
    /// event that the server sends through the Conversions API. Letters, digits and <c>_ . : -</c>, 1 to 64 characters, or
    /// <see langword="null" /> for none.
    /// </summary>
    [Parameter]
    public string? EventId { get; set; }

    /// <summary>Gets or sets the Content Security Policy nonce of the request, written on both script elements, or <see langword="null" /> for none.</summary>
    [Parameter]
    public string? Nonce { get; set; }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">There is no cascading <see cref="HttpContext" />, or the settings are invalid; the message never repeats a setting.</exception>
    /// <exception cref="ArgumentException"><see cref="Nonce" /> or <see cref="EventId" /> has characters that a script must not receive.</exception>
    protected override void OnParametersSet()
    {
        var context = ConsentForm.Require(Context, nameof(MetaPixel));
        TagScript.RequireNonce(Nonce);
        if (EventId is not null && !TagValue.IsEventId(EventId))
        {
            throw new ArgumentException("The event id has characters other than letters, digits and '_', '.', ':', '-', or is longer than 64 characters.", nameof(EventId));
        }

        if (Options.Value.Problem() is { } problem)
        {
            throw new InvalidOperationException("The Meta Pixel settings are invalid: " + problem);
        }

        if (Options.Value.IsActive)
        {
            context.VaryByConsent();
        }
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = Options.Value;
        if (!options.IsActive)
        {
            return;
        }

        var granted = Accessor.GetState(Context!).IsGranted(ConsentCategory.Marketing);
        TagScript.Render(builder, Nonce, MetaPixelScript.Build(options.PixelId!, granted, EventId), granted ? MetaPixelScript.LoaderAddress : null);
    }
}
