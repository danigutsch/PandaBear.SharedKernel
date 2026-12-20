// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.Blazor;

/// <summary>
/// A searchable country control whose value is the ISO 3166-1 alpha-2 code of the chosen <see cref="CountryCode"/>, or empty while
/// none is chosen. A button opens a list of the countries, in the order of their English names, with a search box that filters it.
/// </summary>
/// <remarks>
/// <para>
/// The button carries <c>aria-expanded</c> and <c>aria-controls</c> and the id that <see cref="Id"/> names, which the label and an error
/// summary link point at; its <c>aria-describedby</c> lists the chosen country and any <c>aria-describedby</c> that a surrounding
/// <see cref="FormField{TValue}"/> passes as an extra attribute. Escape closes the list and returns focus to the button. A code
/// that the value holds but <see cref="Countries"/> does not list is shown as its code.
/// </para>
/// <para>
/// The country names are English by default, from <see cref="CountryCode.EnglishName"/>; give <see cref="NameOf"/> to show another
/// language, and the search then matches those names and the code. A flag or any other mark comes from <see cref="Flag"/>, so the
/// control brings no icons, styles or scripts.
/// </para>
/// </remarks>
public sealed class CountrySelector : InputBase<string>
{
    private readonly string _listId = "country-list-" + Guid.NewGuid().ToString("N");
    private bool _isOpen;
    private string _searchText = string.Empty;
    private ElementReference _toggleButton;

    /// <summary>Gets or sets the id of the button, which a label and error summary link point at.</summary>
    [Parameter]
    public string? Id { get; set; }

    /// <summary>Gets or sets the countries offered; every assigned country by English name when <see langword="null"/>.</summary>
    [Parameter]
    public IReadOnlyList<CountryCode>? Countries { get; set; }

    /// <summary>Gets or sets how a country is named; its <see cref="CountryCode.EnglishName"/> when <see langword="null"/>.</summary>
    [Parameter]
    public Func<CountryCode, string>? NameOf { get; set; }

    /// <summary>Gets or sets the mark shown before a country name, such as a flag; it is decorative and hidden from assistive technology.</summary>
    [Parameter]
    public RenderFragment<CountryCode>? Flag { get; set; }

    /// <summary>Gets or sets the copy of the control; English when <see langword="null"/>.</summary>
    [Parameter]
    public CountrySelectorTexts? Texts { get; set; }

    private CountrySelectorTexts CurrentTexts => Texts ?? new CountrySelectorTexts();

    private IReadOnlyList<CountryCode> Offered => Countries ?? CountryCode.AllByEnglishName;

    private string? SelectionId => Id is not null && !string.IsNullOrEmpty(Value) ? $"{Id}-selection" : null;

    private string Name(CountryCode code) => NameOf?.Invoke(code) ?? code.EnglishName;

    /// <inheritdoc />
    protected override bool TryParseValueFromString(string? value, out string result, out string validationErrorMessage)
    {
        result = value ?? string.Empty;
        validationErrorMessage = string.Empty;
        return true;
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var texts = CurrentTexts;
        var selected = string.IsNullOrEmpty(Value) ? null : Offered.FirstOrDefault(code => string.Equals(code.Value, Value, StringComparison.OrdinalIgnoreCase))
            ?? CountryCode.Restore(Value);
        var describedBy = string.Join(' ', new[] { SelectionId, AdditionalAttributes?.GetValueOrDefault("aria-describedby") as string }.OfType<string>());

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "country-selector");
        builder.AddAttribute(2, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, HandleKeyDown));
        RenderToggle(builder, selected, describedBy, texts);
        if (_isOpen)
        {
            RenderMenu(builder, texts);
        }

        builder.CloseElement();
    }

    private void RenderToggle(RenderTreeBuilder builder, CountryCode? selected, string describedBy, CountrySelectorTexts texts)
    {
        builder.OpenElement(3, "button");
        builder.AddAttribute(4, "type", "button");
        builder.AddAttribute(5, "id", Id);
        builder.AddAttribute(6, "class", CssClass);
        builder.AddAttribute(7, "aria-expanded", _isOpen ? "true" : "false");
        builder.AddAttribute(8, "aria-controls", _isOpen ? _listId : null);
        builder.AddAttribute(9, "aria-describedby", describedBy.Length > 0 ? describedBy : null);
        builder.AddAttribute(10, "onclick", EventCallback.Factory.Create(this, Toggle));
        builder.AddElementReferenceCapture(11, element => _toggleButton = element);
        if (selected is { } country)
        {
            RenderFlag(builder, 100, country);
            builder.OpenElement(13, "span");
            builder.AddAttribute(14, "id", SelectionId);
            builder.AddContent(15, Name(country));
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(16, "span");
            builder.AddAttribute(17, "class", "country-selector__placeholder");
            builder.AddContent(18, texts.Placeholder);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void RenderMenu(RenderTreeBuilder builder, CountrySelectorTexts texts)
    {
        builder.OpenElement(19, "div");
        builder.AddAttribute(20, "id", _listId);
        builder.AddAttribute(21, "class", "country-selector__menu");
        builder.OpenElement(22, "input");
        builder.AddAttribute(23, "type", "text");
        builder.AddAttribute(24, "class", "country-selector__search");
        builder.AddAttribute(25, "aria-label", texts.SearchLabel);
        builder.AddAttribute(26, "placeholder", texts.SearchPlaceholder);
        builder.AddAttribute(27, "value", _searchText);
        builder.AddAttribute(28, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, args => _searchText = args.Value as string ?? string.Empty));
        builder.SetUpdatesAttributeName("value");
        builder.CloseElement();
        var matches = Matches();
        builder.OpenElement(29, "div");
        builder.AddAttribute(30, "class", "country-selector__list");
        foreach (var country in matches)
        {
            builder.OpenElement(31, "button");
            builder.SetKey(country.Value);
            builder.AddAttribute(32, "type", "button");
            builder.AddAttribute(33, "class", "country-selector__item");
            builder.AddAttribute(34, "onclick", EventCallback.Factory.Create(this, async () => await Select(country).ConfigureAwait(false)));
            RenderFlag(builder, 110, country);
            builder.OpenElement(36, "span");
            builder.AddContent(37, Name(country));
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.OpenElement(38, "div");
        builder.AddAttribute(39, "role", "status");
        builder.AddAttribute(40, "class", "country-selector__status");
        if (matches.Count == 0)
        {
            builder.AddContent(41, texts.NoResults);
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    private void RenderFlag(RenderTreeBuilder builder, int sequence, CountryCode country)
    {
        if (Flag is null)
        {
            return;
        }

        builder.OpenElement(sequence, "span");
        builder.AddAttribute(sequence + 1, "class", "country-selector__flag");
        builder.AddAttribute(sequence + 2, "aria-hidden", "true");
        builder.AddContent(sequence + 3, Flag(country));
        builder.CloseElement();
    }

    private List<CountryCode> Matches()
    {
        var query = _searchText.Trim();
        return [.. Offered.Where(code => query.Length == 0
            || Name(code).Contains(query, StringComparison.OrdinalIgnoreCase)
            || code.Value.Contains(query, StringComparison.OrdinalIgnoreCase))];
    }

    private void Toggle()
    {
        _isOpen = !_isOpen;
        _searchText = string.Empty;
    }

    private async Task HandleKeyDown(KeyboardEventArgs args)
    {
        if (_isOpen && args.Key == "Escape")
        {
            await Close().ConfigureAwait(true);
        }
    }

    private async Task Select(CountryCode country)
    {
        CurrentValue = country.Value;
        await Close().ConfigureAwait(true);
    }

    private async Task Close()
    {
        _isOpen = false;
        _searchText = string.Empty;
        await FocusHelper.TryFocus(_toggleButton).ConfigureAwait(true);
    }
}
