// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;

namespace SharedKernel.Blazor;

/// <summary>
/// A form control that picks one option from a set too large to list: a search box over a <c>select</c> that holds only the options of
/// the current search, at most <see cref="Limit"/> of them. The options come from <see cref="Load"/>, through an
/// <see cref="OptionSearch{TOption}"/>, so a burst of keystrokes sends one query and only the latest answer applies.
/// </summary>
/// <remarks>
/// <para>
/// Bind it with <c>@bind-Value</c> to a nullable key. Nothing is fetched while prerendering; the first search runs after the first
/// render. A chosen key that is not among the results, such as a saved choice or one made in an earlier search, stays selectable with
/// <see cref="SelectedLabel"/>, or with the option that <see cref="Find"/> loads for it. The status text is one polite live region.
/// </para>
/// <para>
/// A failed load never fails the page: <see cref="OptionLoadFailedException"/> shows its copy, any other exception is reported through
/// <see cref="IUiFailureReporter"/> under <see cref="OperationName"/> and shows <see cref="OptionPickerTexts.LoadFailed"/>. While a load
/// has failed and <see cref="UnavailableMessage"/> is set, that message replaces the alert, for a form that can still use its retained
/// choice. Render it inside a <see cref="FormField{TValue}"/> or give the controls the ids that the parameters name; extra attributes
/// go to the <c>select</c>.
/// </para>
/// </remarks>
/// <typeparam name="TKey">The key type, such as <see cref="Guid"/> or <see cref="int"/>.</typeparam>
/// <typeparam name="TOption">The option type, typically a small projection with a key and a display name.</typeparam>
public sealed class OptionPicker<TKey, TOption> : InputBase<TKey?>
    where TKey : struct, IEquatable<TKey>
    where TOption : class
{
    private readonly CancellationTokenSource _lifetime = new();
    private OptionSearch<TOption>? _search;
    // The text as typed. The search trims it, and rendering the trimmed query would remove a space as it is typed.
    private string _typed = string.Empty;
    private TOption? _selected;
    private string? _errorMessage;
    private bool _disposed;

    /// <summary>Gets or sets the search. It receives the trimmed query, the most options to return and a token that a newer search cancels.</summary>
    [Parameter]
    [EditorRequired]
    public Func<string, int, CancellationToken, Task<ListSlice<TOption>>>? Load { get; set; }

    /// <summary>Gets or sets how an option is identified.</summary>
    [Parameter]
    [EditorRequired]
    public Func<TOption, TKey>? KeyOf { get; set; }

    /// <summary>Gets or sets how an option is shown in the list.</summary>
    [Parameter]
    [EditorRequired]
    public Func<TOption, string>? LabelOf { get; set; }

    /// <summary>
    /// Gets or sets how the option of a chosen key that the first search did not return is found, for example a saved choice. It may
    /// return <see langword="null"/>. Without it, <see cref="SelectedLabel"/> or <see cref="OptionPickerTexts.SelectedFallback"/> names it.
    /// </summary>
    [Parameter]
    public Func<TKey, CancellationToken, Task<TOption?>>? Find { get; set; }

    /// <summary>Gets or sets the label of the chosen option when the form already has it, so that nothing is searched for it.</summary>
    [Parameter]
    public string? SelectedLabel { get; set; }

    /// <summary>Gets or sets the most options one search shows; <see cref="ImagePicker.DefaultSearchLimit"/> by default.</summary>
    [Parameter]
    public int Limit { get; set; } = ImagePicker.DefaultSearchLimit;

    /// <summary>Gets or sets the id of the <c>select</c>; its label points at it.</summary>
    [Parameter]
    [EditorRequired]
    public string FieldId { get; set; } = string.Empty;

    /// <summary>Gets or sets the id of the search box.</summary>
    [Parameter]
    [EditorRequired]
    public string SearchId { get; set; } = string.Empty;

    /// <summary>Gets or sets the label of the <c>select</c>.</summary>
    [Parameter]
    [EditorRequired]
    public string FieldLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets the label of the search box.</summary>
    [Parameter]
    [EditorRequired]
    public string SearchLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets the text of the empty choice, such as "-- Select Customer --".</summary>
    [Parameter]
    [EditorRequired]
    public string EmptyLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the field needs a value: the label then ends with a star that assistive technology skips, and the <c>select</c> is <c>aria-required</c>.</summary>
    [Parameter]
    public bool Required { get; set; }

    /// <summary>Gets or sets whether the form is read-only.</summary>
    [Parameter]
    public bool Disabled { get; set; }

    /// <summary>Gets or sets the message that replaces the alert of a failed load while the form can use its retained choice.</summary>
    [Parameter]
    public string? UnavailableMessage { get; set; }

    /// <summary>Gets or sets the name under which a failed load is reported; a code-chosen constant.</summary>
    [Parameter]
    [EditorRequired]
    public string OperationName { get; set; } = string.Empty;

    /// <summary>Gets or sets the callback for a newly chosen or cleared option.</summary>
    [Parameter]
    public EventCallback<TOption?> ChoiceChanged { get; set; }

    /// <summary>Gets or sets the copy of the picker; English when <see langword="null"/>.</summary>
    [Parameter]
    public OptionPickerTexts? Texts { get; set; }

    [Inject]
    private IUiFailureReporter Failures { get; set; } = default!;

    private OptionPickerTexts CurrentTexts => Texts ?? new OptionPickerTexts();

    private bool IsInert => Disabled || _search is not { IsStarted: true };

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        ArgumentNullException.ThrowIfNull(Load);
        ArgumentNullException.ThrowIfNull(KeyOf);
        ArgumentNullException.ThrowIfNull(LabelOf);
        ArgumentException.ThrowIfNullOrWhiteSpace(FieldId);
        ArgumentException.ThrowIfNullOrWhiteSpace(SearchId);
        ArgumentException.ThrowIfNullOrWhiteSpace(OperationName);
        _search = new OptionSearch<TOption>(LoadOptions, Limit);
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (Disabled || _search is not { IsStarted: false } search)
        {
            return;
        }

        try
        {
            var ct = _lifetime.Token;
            await search.Start(ct).ConfigureAwait(true);
            if (CurrentValue is { } key && SelectedLabel is null && !ct.IsCancellationRequested)
            {
                await Hydrate(key, ct).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (_disposed)
        {
            return;
        }

        if (!_disposed)
        {
            StateHasChanged();
        }
    }

    /// <inheritdoc />
    /// <remarks>The picker has no text field that carries the key, so no text is a valid selection.</remarks>
    protected override bool TryParseValueFromString(string? value, out TKey? result, out string validationErrorMessage)
    {
        result = null;
        validationErrorMessage = CurrentTexts.InvalidSelection;
        return false;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _search?.Dispose();
            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var search = _search!;
        var inert = IsInert;

        RenderSearch(builder, search, inert);
        RenderSelect(builder, search, inert);
        RenderStatus(builder, search, CurrentTexts);
    }

    private void RenderSearch(RenderTreeBuilder builder, OptionSearch<TOption> search, bool inert)
    {
        builder.OpenElement(0, "label");
        builder.AddAttribute(1, "for", SearchId);
        builder.AddContent(2, SearchLabel);
        builder.CloseElement();
        builder.OpenElement(3, "input");
        builder.AddAttribute(4, "id", SearchId);
        builder.AddAttribute(5, "type", "search");
        builder.AddAttribute(6, "aria-controls", FieldId);
        builder.AddAttribute(7, "maxlength", OptionSearch<TOption>.MaxQueryLength);
        builder.AddAttribute(8, "disabled", inert);
        builder.AddAttribute(9, "value", _typed);
        builder.AddAttribute(10, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, SearchChanged));
        builder.SetUpdatesAttributeName("value");
        builder.CloseElement();
    }

    private void RenderSelect(RenderTreeBuilder builder, OptionSearch<TOption> search, bool inert)
    {
        builder.OpenElement(11, "label");
        builder.AddAttribute(12, "for", FieldId);
        builder.AddContent(13, FieldLabel);
        if (Required)
        {
            builder.OpenElement(14, "span");
            builder.AddAttribute(15, "class", "required-mark");
            builder.AddAttribute(16, "aria-hidden", "true");
            builder.AddContent(17, " *");
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.OpenElement(18, "select");
        builder.AddMultipleAttributes(19, AdditionalAttributes);
        builder.AddAttribute(20, "id", FieldId);
        builder.AddAttribute(21, "name", NameAttributeValue);
        builder.AddAttribute(22, "class", CssClass);
        builder.AddAttribute(23, "disabled", inert);
        if (Required)
        {
            builder.AddAttribute(24, "aria-required", "true");
        }

        builder.AddAttribute(25, "value", CurrentValue is { } shown ? Format(shown) : string.Empty);
        builder.AddAttribute(26, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, SelectionChanged));
        builder.OpenElement(27, "option");
        builder.AddAttribute(28, "value", string.Empty);
        builder.AddContent(29, EmptyLabel);
        builder.CloseElement();
        if (CurrentValue is { } current && !search.Results.Any(option => KeyOf!(option).Equals(current)))
        {
            builder.OpenElement(30, "option");
            builder.AddAttribute(31, "value", Format(current));
            builder.AddContent(32, RetainedLabel(current));
            builder.CloseElement();
        }

        foreach (var option in search.Results)
        {
            builder.OpenElement(33, "option");
            builder.SetKey(KeyOf!(option));
            builder.AddAttribute(34, "value", Format(KeyOf!(option)));
            builder.AddContent(35, LabelOf!(option));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void RenderStatus(RenderTreeBuilder builder, OptionSearch<TOption> search, OptionPickerTexts texts)
    {
        builder.OpenElement(36, "div");
        builder.AddAttribute(37, "role", "status");
        builder.AddAttribute(38, "aria-atomic", "true");
        builder.AddAttribute(39, "class", "form-text");
        if (search.IsSearching)
        {
            builder.AddContent(40, texts.Searching);
        }
        else if (_errorMessage is null)
        {
            builder.AddContent(41, search.Status(texts.ShownFormat, texts.NoMatchesFormat));
        }

        builder.CloseElement();
        if (search.IsTruncated)
        {
            builder.OpenElement(42, "p");
            builder.AddAttribute(43, "class", "form-text");
            builder.AddContent(44, texts.Truncated);
            builder.CloseElement();
        }

        if (_errorMessage is not null && UnavailableMessage is not null)
        {
            builder.OpenElement(45, "div");
            builder.AddAttribute(46, "class", "form-text option-picker__unavailable");
            builder.AddAttribute(47, "role", "status");
            builder.AddContent(48, UnavailableMessage);
            builder.CloseElement();
        }
        else if (_errorMessage is not null)
        {
            builder.OpenElement(49, "div");
            builder.AddAttribute(50, "class", "option-picker__error");
            builder.AddAttribute(51, "role", "alert");
            builder.AddContent(52, _errorMessage);
            builder.CloseElement();
        }
    }

    private static string Format(TKey key) => Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty;

    private string RetainedLabel(TKey key) =>
        _selected is { } option && KeyOf!(option).Equals(key)
            ? LabelOf!(option)
            : SelectedLabel ?? CurrentTexts.SelectedFallback;

    private async Task SearchChanged(ChangeEventArgs args)
    {
        _errorMessage = null;
        _typed = args.Value as string ?? string.Empty;
        await _search!.Search(_typed, _lifetime.Token).ConfigureAwait(true);
    }

    private async Task SelectionChanged(ChangeEventArgs args)
    {
        var text = args.Value as string;
        var option = string.IsNullOrEmpty(text)
            ? null
            : _search!.Results.FirstOrDefault(candidate => string.Equals(Format(KeyOf!(candidate)), text, StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(text) && option is null)
        {
            // WHY: the retained choice, which is not among the results, or text that no option has: nothing changes.
            return;
        }

        var previous = CurrentValue;
        CurrentValue = option is null ? null : KeyOf!(option);
        if (!EqualityComparer<TKey?>.Default.Equals(CurrentValue, previous))
        {
            _selected = option;
            await ChoiceChanged.InvokeAsync(_selected).ConfigureAwait(true);
        }
    }

    private async Task<ListSlice<TOption>> LoadOptions(string query, int limit, CancellationToken ct)
    {
        try
        {
            return await Load!(query, limit, ct).ConfigureAwait(true);
        }
        catch (OptionLoadFailedException exception)
        {
            _errorMessage = exception.Message;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            Failures.Report(exception, OperationName);
            _errorMessage = CurrentTexts.LoadFailed;
        }

        return new ListSlice<TOption>([], 0);
    }

    private async Task Hydrate(TKey key, CancellationToken ct)
    {
        _selected = _search!.Results.FirstOrDefault(option => KeyOf!(option).Equals(key));
        if (_selected is not null || Find is null)
        {
            return;
        }

        try
        {
            var found = await Find(key, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            if (CurrentValue is { } current && current.Equals(key))
            {
                _selected = found;
            }
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            Failures.Report(exception, OperationName + ".selection");
        }
    }
}
