using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The consent banner, rendered only while <see cref="ConsentState.IsDecisionNeeded" /> is <see langword="true" />. "Accept all",
/// "Reject all" and "Choose" look the same, and no category is preselected. "Choose" opens a native <c>details</c> element with a
/// checkbox for each category that needs consent, taken from the <see cref="PrivacyCatalog" />. The form posts to the endpoints that
/// <c>MapConsent</c> maps, with the antiforgery token, so it needs no script. It is a non-modal <c>dialog</c> named by its title and
/// traps no focus.
/// </summary>
/// <remarks>
/// Render it with static server rendering: it needs the cascading <see cref="HttpContext" />. Its markup follows the visitor's consent, so
/// it calls <see cref="ConsentResponseExtensions.VaryByConsent" /> and the page is never marked for shared caches.
/// </remarks>
public sealed partial class ConsentBanner
{
    private bool _show;
    private ConsentTexts _texts = null!;
    private IReadOnlyList<ConsentCategory> _categories = [];
    private string _accept = string.Empty;
    private string _reject = string.Empty;
    private string _save = string.Empty;
    private string _returnUrl = "/";

    /// <summary>Gets or sets the words, or <see langword="null" /> for those of the current UI culture.</summary>
    [Parameter]
    public ConsentTexts? Texts { get; set; }

    /// <summary>
    /// Gets or sets content shown below the description and above the buttons, such as links to the cookie policy and the privacy
    /// notice, so the visitor can read them before deciding.
    /// </summary>
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>Gets or sets CSS classes added to the root element after <c>consent-banner</c>.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets additional HTML attributes applied to the root element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [CascadingParameter]
    private HttpContext? Context { get; set; }

    [Inject]
    private IConsentAccessor Accessor { get; set; } = null!;

    [Inject]
    private IOptions<ConsentOptions> Options { get; set; } = null!;

    [Inject]
    private PrivacyCatalog Catalog { get; set; } = null!;

    private string CssClass => string.IsNullOrWhiteSpace(Class) ? "consent-banner" : "consent-banner " + Class;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">There is no cascading <see cref="HttpContext" />, because the component renders in an interactive circuit.</exception>
    protected override void OnParametersSet()
    {
        var context = ConsentForm.Require(Context, nameof(ConsentBanner));
        context.VaryByConsent();
        _show = Accessor.GetState(context).IsDecisionNeeded;
        if (!_show)
        {
            return;
        }

        _texts = Texts ?? ConsentTexts.For(CultureInfo.CurrentUICulture);
        _categories = Catalog.CategoriesRequiringConsent;
        var options = Options.Value;
        _accept = ConsentForm.Action(context, options, "accept");
        _reject = ConsentForm.Action(context, options, "reject");
        _save = ConsentForm.Action(context, options, "save");
        _returnUrl = ConsentForm.ReturnUrl(context);
    }
}
