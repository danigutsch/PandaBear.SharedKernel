namespace SharedKernel.Inventory.Tool;

/// <summary>One column of a registry table: a field of each entry, or the flags that an entry carries.</summary>
/// <param name="Header">The column header.</param>
/// <param name="Field">The dotted path of the field that fills the column, or <see langword="null"/> for a flags column.</param>
/// <param name="Code">Whether the cell is set in code style.</param>
/// <param name="Required">Whether an entry without the field is an error rather than an empty cell.</param>
/// <param name="Limit">The most characters of a cell, or zero for no limit.</param>
/// <param name="Flags">The flags of a flags column, in the order they are listed, or an empty list.</param>
internal sealed record SecretsDocColumn(string Header, string? Field, bool Code, bool Required, int Limit, IReadOnlyList<SecretsDocFlag> Flags);
