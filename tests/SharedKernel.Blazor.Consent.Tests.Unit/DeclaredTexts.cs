using System.Globalization;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Lists the texts of a catalog that a visitor reads.</summary>
internal static class DeclaredTexts
{
    /// <summary>The Brazilian Portuguese words of the package.</summary>
    public static readonly ConsentTexts Portuguese = ConsentTexts.For(new CultureInfo("pt-BR"));

    /// <summary>Gets every purpose, data category and region that the declarations state, as declared.</summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>Each text once.</returns>
    public static string[] Of(PrivacyCatalog catalog) =>
        [.. OfProcessing(catalog).Concat(catalog.Declarations.SelectMany(static declaration => declaration.Cookies).Select(static cookie => cookie.Purpose)).Distinct(StringComparer.Ordinal)];

    /// <summary>Gets the texts of <see cref="Of"/> except the purposes of single cookies, which only the cookie table shows.</summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>Each text once.</returns>
    public static string[] OfProcessing(PrivacyCatalog catalog) =>
    [
        .. catalog.Declarations
            .SelectMany(static declaration => declaration.DataCategories.Append(declaration.Purpose).Append(declaration.Processor?.Region).OfType<string>())
            .Distinct(StringComparer.Ordinal),
    ];

    /// <summary>Gets the texts of <see cref="Of"/> that the cookie table shows: the purposes of the declarations without a processor are not in it.</summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>Each text once.</returns>
    public static string[] OfTable(PrivacyCatalog catalog) =>
        [.. Of(catalog).Except(catalog.Declarations.Where(static declaration => declaration.Processor is null).Select(static declaration => declaration.Purpose), StringComparer.Ordinal)];

    /// <summary>Checks that a text shows the Brazilian Portuguese words of declared texts and not the declared ones.</summary>
    /// <param name="shown">The text a visitor reads.</param>
    /// <param name="declared">The declared texts.</param>
    public static void ShouldShowInPortuguese(this string shown, IReadOnlyCollection<string> declared)
    {
        declared.ShouldNotBeEmpty();
        declared.Where(text => !shown.Contains(Portuguese.DeclaredText(text), StringComparison.Ordinal)).ShouldBeEmpty("every declared text is shown in Brazilian Portuguese");
        declared.Where(text => shown.Contains(text, StringComparison.Ordinal)).ShouldBeEmpty("no declared text is shown in English");
    }
}
