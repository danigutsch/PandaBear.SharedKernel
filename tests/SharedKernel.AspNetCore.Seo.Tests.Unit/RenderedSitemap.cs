using System.Xml.Linq;

namespace SharedKernel.AspNetCore.Seo.Tests.Unit;

/// <summary>The XML that <see cref="SitemapXmlSerializer"/> wrote for some entries, as text and as a document.</summary>
internal sealed class RenderedSitemap
{
    private static readonly XNamespace Sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";

    private RenderedSitemap(string text) => Text = text;

    /// <summary>Gets the serialized XML text.</summary>
    public string Text { get; }

    /// <summary>Gets the serialized XML parsed as a document.</summary>
    public XDocument Document => XDocument.Parse(Text);

    /// <summary>Serializes <paramref name="entries"/> and reads the stream to its end.</summary>
    /// <param name="entries">The entries to serialize.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<RenderedSitemap> Of(IEnumerable<SitemapEntry> entries, CancellationToken ct)
    {
        await using var stream = await SitemapXmlSerializer.Serialize(entries, ct);
        using var reader = new StreamReader(stream);
        return new RenderedSitemap(await reader.ReadToEndAsync(ct));
    }

    /// <summary>Gets the url elements of the sitemap.</summary>
    public XElement[] Urls() => Document.Root.ShouldNotBeNull().Elements(Sitemap + "url").ToArray();

    /// <summary>Asserts that the sitemap holds exactly one url element and returns it.</summary>
    public XElement ShouldHaveSingleUrl() => Urls().ShouldHaveSingleItem();
}
