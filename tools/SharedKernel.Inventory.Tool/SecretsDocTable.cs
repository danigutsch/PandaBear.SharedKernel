namespace SharedKernel.Inventory.Tool;

/// <summary>One table of the generated block: the registry list it renders, its heading and its columns.</summary>
/// <param name="List">The top-level registry key whose list of entries the table renders.</param>
/// <param name="Heading">The heading line, to which the entry total and the counts are appended.</param>
/// <param name="Counts">The figures that follow the total in the heading.</param>
/// <param name="Columns">The columns, in order.</param>
internal sealed record SecretsDocTable(string List, string Heading, IReadOnlyList<SecretsDocCount> Counts, IReadOnlyList<SecretsDocColumn> Columns);
