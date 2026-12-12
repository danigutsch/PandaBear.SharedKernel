using System.Text.Json.Serialization;
using SharedKernel.DocumentRendering;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Represents a stable, classified field with its generated value and an optional staff override.</summary>
/// <param name="Id">The field identifier, unique within the document.</param>
/// <param name="Label">The display label of the field.</param>
/// <param name="Value">The value generated from the source.</param>
/// <param name="PrivacyClassification">The application's classification of the value.</param>
/// <param name="IsEditable">Whether staff can override the value.</param>
public sealed record DocumentContentField(
    string Id,
    string Label,
    string Value,
    DocumentPrivacyClassification PrivacyClassification,
    bool IsEditable)
{
    /// <summary>Gets the staff override that replaces the generated value when rendering, or null.</summary>
    /// <remarks>Templates leave it null; generation rejects content that carries an override.</remarks>
    public string? StaffOverride { get; init; }

    /// <summary>Gets the value to present and render: the staff override when present, otherwise the generated value.</summary>
    [JsonIgnore]
    public string RenderedValue => StaffOverride ?? Value;

    /// <summary>Returns a diagnostic representation that omits the field payload.</summary>
    /// <returns>The redacted representation.</returns>
    public override string ToString() => $"{nameof(DocumentContentField)} [redacted]";

    /// <summary>Returns whether the field has the identity, label, value and classification the workflow requires.</summary>
    internal bool IsComplete =>
        !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Label) && Value is not null &&
        PrivacyClassification != DocumentPrivacyClassification.None && Enum.IsDefined(PrivacyClassification) &&
        (StaffOverride is null || IsEditable);
}
