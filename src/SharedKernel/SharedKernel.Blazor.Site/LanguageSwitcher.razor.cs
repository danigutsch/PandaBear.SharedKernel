using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Site;

/// <summary>
/// A labelled navigation with one link per language, or, with <see cref="PostsChoice" />, a labelled form with one submit button per
/// language. Each link carries <c>hreflang</c> and <c>lang</c>, and each button <c>lang</c>, so its label is read in its own language,
/// and the current language gets <c>aria-current="true"</c>. No script is involved.
/// </summary>
public sealed partial class LanguageSwitcher
{
    /// <summary>Gets or sets the accessible name of the navigation, for example "Language". Caller-supplied so it can be localized.</summary>
    [Parameter]
    [EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the languages.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<LanguageLink> Languages { get; set; } = [];

    /// <summary>
    /// Gets or sets whether choosing a language posts to <see cref="LanguageLink.Href" /> instead of following it, for a site that
    /// remembers the choice. Each address is then the endpoint of the choice, such as <c>CultureChoice.AddressOrHome</c> of
    /// <c>PandaBear.SharedKernel.AspNetCore.Localization</c> gives. The default is <see langword="false" />.
    /// </summary>
    [Parameter]
    public bool PostsChoice { get; set; }

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Label);
        ArgumentNullException.ThrowIfNull(Languages);
        foreach (var language in Languages)
        {
            ArgumentNullException.ThrowIfNull(language, nameof(Languages));
            ArgumentNullException.ThrowIfNull(language.Culture, nameof(Languages));
            ArgumentException.ThrowIfNullOrWhiteSpace(language.Label, nameof(Languages));
            ArgumentNullException.ThrowIfNull(language.Href, nameof(Languages));
        }
    }
}
