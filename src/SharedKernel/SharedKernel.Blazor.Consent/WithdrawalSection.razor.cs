using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Consent;

/// <summary>The section of the privacy notice that links the consent preferences. It renders nothing when no declaration needs consent.</summary>
public sealed partial class WithdrawalSection
{
    /// <summary>Gets or sets the address of the page or element that holds <see cref="ConsentPreferences" />.</summary>
    [Parameter]
    [EditorRequired]
    public string PreferencesHref { get; set; } = string.Empty;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A declaration needs consent and <see cref="PreferencesHref" /> is blank.</exception>
    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        if (Catalog.RequiresConsent && string.IsNullOrWhiteSpace(PreferencesHref))
        {
            throw new InvalidOperationException($"Set {nameof(PreferencesHref)} to the page that holds {nameof(ConsentPreferences)}: a declaration needs consent, so the notice must say where to withdraw it.");
        }
    }
}
