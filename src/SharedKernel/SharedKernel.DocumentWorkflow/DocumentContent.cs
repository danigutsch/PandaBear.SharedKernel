using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.DocumentRendering;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Contains the immutable structure presented for review and rendering: ordered sections of classified fields.</summary>
public sealed class DocumentContent
{
    /// <summary>Creates document content from validated sections and captured branding.</summary>
    /// <param name="language">The content language.</param>
    /// <param name="title">The document title.</param>
    /// <param name="sections">The sections in rendering order.</param>
    /// <param name="branding">The optional captured branding.</param>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when structural text is blank, no section is given, or field identifiers repeat across sections.</exception>
    public DocumentContent(string language, string title, IEnumerable<DocumentContentSection> sections, DocumentBrandingSnapshot? branding)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(sections);
        var snapshot = sections.ToImmutableArray();
        if (snapshot.IsEmpty || snapshot.Any(static section => section is null))
        {
            throw new ArgumentException("Document content requires at least one section.", nameof(sections));
        }

        var identifiers = snapshot.SelectMany(static section => section.Fields).Select(static field => field.Id).ToArray();
        if (identifiers.Distinct(StringComparer.Ordinal).Count() != identifiers.Length)
        {
            throw new ArgumentException("Field identifiers must be unique across the document.", nameof(sections));
        }

        Language = language;
        Title = title;
        Sections = snapshot;
        Branding = branding;
    }

    /// <summary>Gets the language presented for review.</summary>
    public string Language { get; }

    /// <summary>Gets the document title.</summary>
    public string Title { get; }

    /// <summary>Gets the ordered sections.</summary>
    public ImmutableArray<DocumentContentSection> Sections { get; }

    /// <summary>Gets the branding captured while generating the draft.</summary>
    public DocumentBrandingSnapshot? Branding { get; }

    /// <summary>Finds a field by its identifier.</summary>
    /// <param name="fieldId">The field identifier.</param>
    /// <returns>The field, or null when the document has no such field.</returns>
    public DocumentContentField? FindField(string fieldId) =>
        Sections.SelectMany(static section => section.Fields)
            .FirstOrDefault(field => string.Equals(field.Id, fieldId, StringComparison.Ordinal));

    /// <summary>Projects every section to the renderer contract, using staff overrides where present.</summary>
    /// <returns>A structured request for a document renderer.</returns>
    public DocumentRenderRequest ToRenderRequest() =>
        new(Language, Title, [.. Sections.Select(static section => new DocumentSection(section.Heading, [.. section.Fields
            .Select(static field => new DocumentField(field.Label, field.RenderedValue, field.PrivacyClassification))]))], Branding);

    /// <summary>Gets whether any field carries a staff override.</summary>
    internal bool HasStaffOverrides => Sections.Any(static section => section.Fields.Any(static item => item.StaffOverride is not null));

    /// <summary>Replaces the staff override of one field while preserving the structure and branding.</summary>
    internal DocumentContent WithStaffOverride(string fieldId, string value) =>
        Rebuild(field => string.Equals(field.Id, fieldId, StringComparison.Ordinal) ? field with { StaffOverride = value } : field);

    /// <summary>
    /// Carries each staff override of the previous content to the field with the same identifier when both fields are
    /// editable and the generated value is unchanged.
    /// </summary>
    internal DocumentContent CarryStaffOverrides(DocumentContent previous) =>
        Rebuild(field => previous.FindField(field.Id) is { IsEditable: true, StaffOverride: { } carried } prior &&
            field.IsEditable && string.Equals(prior.Value, field.Value, StringComparison.Ordinal)
                ? field with { StaffOverride = carried }
                : field);

    /// <summary>Computes the review digest from the version-one structured content encoding.</summary>
    internal string CalculateHash(Guid lineageId, Guid revisionId, int number, DocumentOrigin origin)
    {
        var fingerprint = new DocumentReviewFingerprint(lineageId, revisionId, number, origin, this);
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            fingerprint, DocumentContentJsonContext.Default.DocumentReviewFingerprint)));
    }

    private DocumentContent Rebuild(Func<DocumentContentField, DocumentContentField> change) =>
        new(Language, Title, [.. Sections.Select(section => new DocumentContentSection(section.Heading, [.. section.Fields.Select(change)]))], Branding);
}
