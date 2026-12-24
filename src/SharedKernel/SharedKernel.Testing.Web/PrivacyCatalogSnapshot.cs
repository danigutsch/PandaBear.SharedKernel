using System.Globalization;
using System.Text;
using SharedKernel.Privacy;

namespace SharedKernel.Testing.Web;

/// <summary>
/// Renders a <see cref="PrivacyCatalog"/> as stable text, so a snapshot test shows in review every change to what an application
/// stores in the browser or sends to a processor. Pass the text to <c>SnapshotText.Normalize</c> of
/// <c>SharedKernel.Testing.Snapshots</c> before comparing it with the approved file.
/// </summary>
public static class PrivacyCatalogSnapshot
{
    /// <summary>Renders the catalog: its version, then every declaration with its cookies, storage keys, data categories and processor.</summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>Text with LF line endings that does not depend on the culture, the machine or the registration order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <see langword="null"/>.</exception>
    public static string Render(PrivacyCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        var text = new StringBuilder();
        text.Append("version: ").Append(catalog.Version).Append('\n');
        text.Append("requires consent: ").Append(List(catalog.CategoriesRequiringConsent.Select(static category => category.ToString()))).Append('\n');
        foreach (var declaration in catalog.Declarations)
        {
            text.Append('\n').Append("feature: ").Append(declaration.Feature).Append('\n');
            Line(text, "purpose", declaration.Purpose);
            Line(text, "category", declaration.Category.ToString());
            Line(text, "requires consent", declaration.RequiresConsent ? "yes" : "no");
            Line(text, "retention", declaration.Retention?.ToString() ?? "session");
            Line(text, "storage keys", List(declaration.BrowserStorageKeys.Order(StringComparer.Ordinal)));
            Line(text, "data", List(declaration.DataCategories.Order(StringComparer.Ordinal)));
            Line(text, "processor", declaration.Processor is { } processor ? Processor(processor) : "none");
            foreach (var cookie in declaration.Cookies.OrderBy(static cookie => cookie.Name, StringComparer.Ordinal))
            {
                var name = cookie.IsPrefix ? cookie.Name + "*" : cookie.Name;
                Line(text, "cookie", $"{name} | {cookie.Category} | {Span(cookie.Lifetime)} | {(cookie.FirstParty ? "first party" : "third party")} | {cookie.Purpose}");
            }
        }

        return text.ToString();
    }

    private static string Processor(ProcessorDeclaration processor) =>
        $"{processor.Name} | {processor.Region} | {(processor.SelfHosted ? "self-hosted" : "third party")} | {processor.NoticeLink?.AbsoluteUri ?? "no notice link"}";

    private static string Span(TimeSpan? span) => span?.ToString("c", CultureInfo.InvariantCulture) ?? "session";

    private static string List(IEnumerable<string> values) => string.Join(", ", values) is { Length: > 0 } joined ? joined : "none";

    private static void Line(StringBuilder text, string label, string value) => text.Append("  ").Append(label).Append(": ").Append(value).Append('\n');
}
