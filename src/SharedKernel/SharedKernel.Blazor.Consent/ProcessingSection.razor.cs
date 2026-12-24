using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>
/// The section of the privacy notice that lists what the <see cref="PrivacyCatalog" /> declares: each purpose, its legal basis (consent, or
/// the one that the <see cref="OperatorProfile" /> states for the feature), the categories of data, what it stores in the browser and for how long, who receives the data and how long it is kept.
/// </summary>
public sealed partial class ProcessingSection
{
    private LegalBasisStatement? Statement(ProcessingDeclaration declaration) =>
        declaration.RequiresConsent ? null : Profile.FindLegalBasis(declaration.Feature);

    private string? BasisName(ProcessingDeclaration declaration)
    {
        if (declaration.RequiresConsent)
        {
            return Words.Get(NoticeKeys.ProcessingConsent);
        }

        return Statement(declaration)?.Basis is { } basis ? Words.Get(NoticeKeys.Basis(basis)) : null;
    }

    private IEnumerable<string> Details(ProcessingDeclaration declaration)
    {
        if (declaration.DataCategories.Count > 0)
        {
            yield return Words.Format(NoticeKeys.ProcessingData, string.Join(", ", declaration.DataCategories.Select(Words.DeclaredText)));
        }

        var stored = declaration.Cookies
            .Select(cookie => $"{cookie.Name} ({Words.Lifetime(cookie.Lifetime)})")
            .Concat(declaration.BrowserStorageKeys)
            .ToArray();
        if (stored.Length > 0)
        {
            yield return Words.Format(NoticeKeys.ProcessingBrowser, string.Join(", ", stored));
        }

        if (declaration.Processor is { } processor)
        {
            yield return Words.Format(NoticeKeys.ProcessingRecipient, ProcessorName(processor));
        }

        if (declaration.Processor is not null || declaration.Retention is not null)
        {
            var period = declaration.Retention is { } retention ? Words.Retention(retention) : Words.Get(ConsentTexts.LifetimeUnknown);
            yield return Words.Format(NoticeKeys.ProcessingRetention, period);
        }
    }
}
