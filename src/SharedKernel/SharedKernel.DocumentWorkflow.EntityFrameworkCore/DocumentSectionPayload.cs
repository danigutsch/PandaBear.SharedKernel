using System.Collections.Immutable;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Defines a persisted document section.</summary>
/// <param name="Heading">The section heading.</param>
/// <param name="Fields">The ordered classified fields with their staff overrides.</param>
internal sealed record DocumentSectionPayload(string Heading, ImmutableArray<DocumentContentField> Fields);
