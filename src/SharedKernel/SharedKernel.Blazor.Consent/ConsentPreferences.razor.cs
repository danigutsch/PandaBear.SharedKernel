using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// A form to change or withdraw consent later, for a link in the footer. It shows a checkbox for each category that needs consent, set
/// to what the visitor allows now, and a button that saves the choice and one that withdraws every optional category. It renders
/// nothing when no declaration needs consent. It posts to the endpoints that <c>MapConsent</c> maps, with the antiforgery token.
/// </summary>
/// <remarks>
/// Render it with static server rendering: it needs the cascading <see cref="HttpContext" />. Its markup follows the visitor's consent, so
/// it calls <see cref="ConsentResponseExtensions.VaryByConsent" /> and the page is never marked for shared caches.
/// </remarks>
public sealed partial class ConsentPreferences
{
    private bool _show;
    private ConsentTexts _texts = null!;
    private IReadOnlyList<ConsentCategory> _categories = [];
    private IReadOnlyCollection<ConsentCategory> _granted = [];
    private string _status = string.Empty;
    private string _save = string.Empty;
    private string _reject = string.Empty;
    private string _returnUrl = "/";

    /// <summary>Gets or sets the words, or <see langword="null" /> for those of the current UI culture.</summary>
    [Parameter]
    public ConsentTexts? Texts { get; set; }

    /// <summary>Gets or sets CSS classes added to the root element after <c>consent-preferences</c>.</summary>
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

    private string CssClass => string.IsNullOrWhiteSpace(Class) ? "consent-preferences" : "consent-preferences " + Class;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">There is no cascading <see cref="HttpContext" />, because the component renders in an interactive circuit.</exception>
    protected override void OnParametersSet()
    {
        var context = ConsentForm.Require(Context, nameof(ConsentPreferences));
        context.VaryByConsent();
        _categories = Catalog.CategoriesRequiringConsent;
        _show = _categories.Count > 0;
        if (!_show)
        {
            return;
        }

        _texts = Texts ?? ConsentTexts.For(CultureInfo.CurrentUICulture);
        var state = Accessor.GetState(context);
        _granted = [.. _categories.Where(state.IsGranted)];
        _status = _granted.Count == 0
            ? _texts.Get(ConsentTexts.CurrentStatusNone)
            : _texts.Format(ConsentTexts.CurrentStatusGranted, string.Join(", ", _granted.Select(_texts.CategoryName)));
        var options = Options.Value;
        _save = ConsentForm.Action(context, options, "save");
        _reject = ConsentForm.Action(context, options, "reject");
        _returnUrl = ConsentForm.ReturnUrl(context);
    }
}
