using System.Text;

namespace SharedKernel.DocumentRendering.Tests;

/// <summary>
/// Renders requests to HTML text for the paragraph and compatibility tests.
/// </summary>
internal static class DocumentRenderingHelper
{
    /// <summary>
    /// Renders a request with the default renderer and decodes the UTF-8 bytes.
    /// </summary>
    public static string RenderHtml(DocumentRenderRequest request) =>
        Encoding.UTF8.GetString(new HtmlDocumentRenderer().Render(request));

    /// <summary>
    /// Creates a request that holds one section.
    /// </summary>
    public static DocumentRenderRequest RequestWith(DocumentSection section) =>
        new("pt-BR", "Contrato", [section], null);

    /// <summary>
    /// Renders a request that holds only <paramref name="section"/> to HTML text.
    /// </summary>
    public static string RenderSection(DocumentSection section) => RenderHtml(RequestWith(section));

    /// <summary>
    /// Creates the one-section "Tour service contract" request that the branding tests start from.
    /// </summary>
    /// <param name="branding">The captured branding, or <see langword="null"/> for none.</param>
    public static DocumentRenderRequest TourContract(DocumentBrandingSnapshot? branding) =>
        new("en", "Tour service contract", [new DocumentSection("Travel", [new DocumentField("Dates", "2026-07-11", DocumentPrivacyClassification.Public)])], branding);

    /// <summary>
    /// Creates an action that renders a section holding only <paramref name="block"/> as its blocks.
    /// </summary>
    public static Action RenderBlock(DocumentBlock block) =>
        () => RenderHtml(RequestWith(new DocumentSection("S", []) { Blocks = [block] }));
}
