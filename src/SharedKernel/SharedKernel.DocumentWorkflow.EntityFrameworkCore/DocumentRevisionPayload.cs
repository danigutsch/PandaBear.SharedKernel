using System.Collections.Immutable;
using SharedKernel.Review;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Defines the version-two persisted content and review evidence of a document revision.</summary>
/// <param name="Language">The document language.</param>
/// <param name="Title">The document title.</param>
/// <param name="Sections">The ordered sections with their classified fields and staff overrides.</param>
/// <param name="Branding">The captured branding.</param>
/// <param name="Review">The current review version and evidence.</param>
internal sealed record DocumentRevisionPayload(
    string Language, string Title, ImmutableArray<DocumentSectionPayload> Sections, DocumentBrandingPayload? Branding,
    ReviewHistorySnapshot Review)
{
    /// <summary>Projects a revision snapshot onto the stored shape.</summary>
    public static DocumentRevisionPayload From(DocumentRevisionSnapshot snapshot) => new(
        snapshot.Content.Language, snapshot.Content.Title,
        [.. snapshot.Content.Sections.Select(static section => new DocumentSectionPayload(section.Heading, section.Fields))],
        DocumentBrandingPayload.From(snapshot.Content.Branding), snapshot.Review);

    /// <summary>Reconstructs and validates the structured content.</summary>
    /// <exception cref="ArgumentException">Thrown when the stored content is incomplete.</exception>
    public DocumentContent ToContent()
    {
        if (Sections.IsDefault || Sections.Any(static section => section is null || section.Fields.IsDefault))
        {
            throw new ArgumentException("The stored document sections are incomplete.", nameof(Sections));
        }

        return new DocumentContent(
            Language, Title, Sections.Select(static section => new DocumentContentSection(section.Heading, section.Fields)),
            Branding?.ToBranding());
    }
}
