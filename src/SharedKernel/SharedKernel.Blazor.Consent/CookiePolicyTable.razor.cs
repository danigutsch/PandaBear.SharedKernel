using System.Globalization;
using Microsoft.AspNetCore.Components;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The cookies and processors that the <see cref="PrivacyCatalog" /> declares, grouped by category: for each cookie its name, purpose,
/// lifetime and who sets it, and for each processor its region, purpose, the data it receives, its retention and its privacy notice.
/// It renders as plain tables with captions and column headers, needs no script, and needs no HTTP context.
/// </summary>
public sealed partial class CookiePolicyTable
{
    private IReadOnlyList<CategoryGroup> _groups = [];
    private ConsentTexts _texts = null!;

    /// <summary>Gets or sets the words, or <see langword="null" /> for those of the current UI culture.</summary>
    [Parameter]
    public ConsentTexts? Texts { get; set; }

    /// <summary>Gets or sets CSS classes added to the root element after <c>consent-policy</c>.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets or sets additional HTML attributes applied to the root element.</summary>
    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    [Inject]
    private PrivacyCatalog Catalog { get; set; } = null!;

    private string CssClass => string.IsNullOrWhiteSpace(Class) ? "consent-policy" : "consent-policy " + Class;

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        _texts = Texts ?? ConsentTexts.For(CultureInfo.CurrentUICulture);
        _groups = [.. Enum.GetValues<ConsentCategory>().Select(Group).Where(static group => group.Cookies.Count > 0 || group.Processors.Count > 0)];
    }

    private CategoryGroup Group(ConsentCategory category)
    {
        var cookies = Catalog.Declarations
            .SelectMany(static declaration => declaration.Cookies.Select(cookie => (declaration, cookie)))
            .Where(pair => pair.cookie.Category == category)
            .Select(pair => new CookieRow(pair.cookie.Name, _texts.DeclaredText(pair.cookie.Purpose), _texts.Lifetime(pair.cookie.Lifetime), Provider(pair.declaration.Processor, pair.cookie)))
            .ToArray();
        var processors = Catalog.Declarations
            .Where(declaration => declaration.Category == category && declaration.Processor is not null)
            .Select(declaration => new ProcessorRow(
                ProcessorName(declaration.Processor!),
                _texts.DeclaredText(declaration.Processor!.Region),
                _texts.DeclaredText(declaration.Purpose),
                string.Join(", ", declaration.DataCategories.Select(_texts.DeclaredText)),
                declaration.Retention is { } retention ? _texts.Retention(retention) : _texts.Get(ConsentTexts.LifetimeUnknown),
                declaration.Processor.NoticeLink))
            .ToArray();
        return new CategoryGroup(category, cookies, processors);
    }

    private string Provider(ProcessorDeclaration? processor, CookieDeclaration cookie) =>
        processor is not null
            ? ProcessorName(processor)
            : _texts.Get(cookie.FirstParty ? ConsentTexts.PolicyFirstParty : ConsentTexts.PolicyThirdParty);

    private string ProcessorName(ProcessorDeclaration processor) =>
        processor.SelfHosted ? _texts.Format(ConsentTexts.PolicySelfHosted, processor.Recipient) : processor.Recipient;

    private sealed record CategoryGroup(ConsentCategory Category, IReadOnlyList<CookieRow> Cookies, IReadOnlyList<ProcessorRow> Processors);

    private sealed record CookieRow(string Name, string Purpose, string Lifetime, string Provider);

    private sealed record ProcessorRow(string Name, string Region, string Purpose, string Data, string Retention, Uri? Notice);
}
