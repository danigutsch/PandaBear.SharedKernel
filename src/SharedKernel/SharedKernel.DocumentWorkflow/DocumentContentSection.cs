using System.Collections.Immutable;

namespace SharedKernel.DocumentWorkflow;

/// <summary>Groups ordered fields under one heading of a document.</summary>
public sealed class DocumentContentSection
{
    /// <summary>Creates a section from validated fields.</summary>
    /// <param name="heading">The heading shown above the fields.</param>
    /// <param name="fields">The fields in rendering order.</param>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the heading is blank, no field is given, or a field is incomplete.</exception>
    public DocumentContentSection(string heading, IEnumerable<DocumentContentField> fields)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);
        ArgumentNullException.ThrowIfNull(fields);
        var snapshot = fields.ToImmutableArray();
        if (snapshot.IsEmpty || snapshot.Any(static field => field is null || !field.IsComplete))
        {
            throw new ArgumentException(
                "A section requires fields with identifiers, labels, values and privacy classifications; only editable fields carry overrides.",
                nameof(fields));
        }

        Heading = heading;
        Fields = snapshot;
    }

    /// <summary>Gets the heading shown above the fields.</summary>
    public string Heading { get; }

    /// <summary>Gets the ordered fields.</summary>
    public ImmutableArray<DocumentContentField> Fields { get; }
}
