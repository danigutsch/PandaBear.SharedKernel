using System.Globalization;
using System.Net;
using System.Text;
using SharedKernel.Privacy;

namespace PrivacyConsent.Sample;

/// <summary>Renders the privacy catalog as the plain HTML of a cookie policy.</summary>
internal static class CookiePolicyPage
{
    /// <summary>Renders the catalog as an HTML fragment; every value is HTML-encoded.</summary>
    /// <param name="catalog">The privacy catalog.</param>
    /// <returns>The HTML.</returns>
    public static string Render(PrivacyCatalog catalog)
    {
        var html = new StringBuilder("<h1>Cookie policy</h1>");
        html.Append(CultureInfo.InvariantCulture, $"<p>Version {Encode(catalog.Version)}.</p>");
        foreach (var declaration in catalog.Declarations)
        {
            AppendDeclaration(html, declaration);
        }

        return html.ToString();
    }

    private static void AppendDeclaration(StringBuilder html, ProcessingDeclaration declaration)
    {
        html.Append(CultureInfo.InvariantCulture, $"<section><h2>{Encode(declaration.Feature)}</h2><p>{Encode(declaration.Purpose)}</p>");
        html.Append(CultureInfo.InvariantCulture, $"<p>Category: {declaration.Category}. Consent required: {(declaration.RequiresConsent ? "yes" : "no")}.</p>");
        if (declaration.Processor is { } processor)
        {
            html.Append(CultureInfo.InvariantCulture, $"<p>Processor: {Encode(processor.Name)}, {Encode(processor.Region)}.</p>");
        }

        if (declaration.DataCategories.Count > 0)
        {
            html.Append("<p>Data sent:</p><ul>");
            foreach (var data in declaration.DataCategories)
            {
                html.Append(CultureInfo.InvariantCulture, $"<li>{Encode(data)}</li>");
            }

            html.Append("</ul>");
        }

        if (declaration.Cookies.Count > 0)
        {
            AppendCookies(html, declaration);
        }

        html.Append("</section>");
    }

    private static void AppendCookies(StringBuilder html, ProcessingDeclaration declaration)
    {
        html.Append("<table><tr><th>Cookie</th><th>Purpose</th><th>Category</th><th>Lifetime</th></tr>");
        foreach (var cookie in declaration.Cookies)
        {
            var lifetime = cookie.Lifetime is { } span ? $"{span.TotalDays:0} days" : "session";
            var name = cookie.IsPrefix ? cookie.Name + "*" : cookie.Name;
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{Encode(name)}</td><td>{Encode(cookie.Purpose)}</td><td>{cookie.Category}</td><td>{lifetime}</td></tr>");
        }

        html.Append("</table>");
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
