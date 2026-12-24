using System.Globalization;
using Microsoft.AspNetCore.Components;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The <see cref="OperatorProfile.Identification" /> lines on their own, in the texts of the current UI culture, for a page footer: a
/// description list, or nothing when the operator has no line. It reads the <see cref="OperatorProfile" /> that <c>AddOperatorProfile</c>
/// registers and needs no <see cref="PrivacyCatalog" />, no HTTP context and no script.
/// </summary>
public sealed partial class OperatorIdentification
{
    private IList<IdentificationLine> _lines = [];
    private ConsentTexts _words = null!;

    /// <summary>Gets or sets CSS classes added to the root element after <c>operator-identification</c>.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets additional HTML attributes applied to the root element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private OperatorProfile Profile { get; set; } = null!;

    private string CssClass => string.IsNullOrWhiteSpace(Class) ? "operator-identification" : "operator-identification " + Class;

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        _lines = Profile.For(CultureInfo.CurrentUICulture).Identification;
        _words = ConsentTexts.For(CultureInfo.CurrentUICulture);
    }
}
