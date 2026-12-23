using Microsoft.AspNetCore.Components;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The whole privacy notice, rendered from the <see cref="OperatorProfile" /> and the <see cref="PrivacyCatalog" />: every section in the
/// order controller, officer, representative, processing, recipients, transfers, retention, rights, withdrawal and authorities. The
/// officer, representative, transfer, retention and withdrawal sections render only when they apply. To reorder the sections or insert text between
/// them, place the section components on the page instead.
/// </summary>
public sealed partial class PrivacyNotice
{
    /// <summary>Gets or sets the address of the page or element that holds <see cref="ConsentPreferences" />.</summary>
    [Parameter]
    [EditorRequired]
    public string PreferencesHref { get; set; } = string.Empty;
}
