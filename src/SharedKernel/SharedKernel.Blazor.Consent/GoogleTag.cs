using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The Google tag with Consent Mode v2. On every page it writes the <c>consent</c> <c>default</c> call, denying
/// <c>ad_storage</c>, <c>analytics_storage</c>, <c>ad_user_data</c> and <c>ad_personalization</c> (with <c>wait_for_update</c>, and the
/// region defaults of <see cref="GoogleTagOptions.RegionDefaults" />), before anything else. Only when the visitor has consented does it
/// then write the <c>update</c> with the granted signals, the <c>config</c> call and the script element that loads
/// <c>gtag.js</c> from <c>googletagmanager.com</c>; without consent no Google script is loaded. It renders nothing when
/// <see cref="GoogleTagOptions.MeasurementId" /> is not set. Place it in the page's <c>head</c>.
/// </summary>
/// <remarks>
/// Render it with static server rendering: it needs the cascading <see cref="HttpContext" />. Its markup follows the visitor's consent, so
/// it calls <see cref="ConsentResponseExtensions.VaryByConsent" /> and the page is never marked for shared caches.
/// </remarks>
public sealed class GoogleTag : ComponentBase
{
    [CascadingParameter]
    private HttpContext? Context { get; set; }

    [Inject]
    private IConsentAccessor Accessor { get; set; } = null!;

    [Inject]
    private IOptions<GoogleTagOptions> Options { get; set; } = null!;

    /// <summary>Gets or sets the Content Security Policy nonce of the request, written on both script elements, or <see langword="null" /> for none.</summary>
    [Parameter]
    public string? Nonce { get; set; }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">There is no cascading <see cref="HttpContext" />, or the settings are invalid; the message never repeats a setting.</exception>
    /// <exception cref="ArgumentException"><see cref="Nonce" /> is not a base64 or base64url text.</exception>
    protected override void OnParametersSet()
    {
        var context = ConsentForm.Require(Context, nameof(GoogleTag));
        TagScript.RequireNonce(Nonce);
        if (Options.Value.Problem() is { } problem)
        {
            throw new InvalidOperationException("The Google tag settings are invalid: " + problem);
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

        var state = Accessor.GetState(Context!);
        var granted = GoogleTagScript.GrantedBy(state.IsGranted, options.AdvertisingSignals);
        var source = granted == GoogleConsentSignals.None ? null : GoogleTagScript.LoaderAddress + options.MeasurementId;
        TagScript.Render(builder, Nonce, GoogleTagScript.Build(options, granted), source);
    }
}
