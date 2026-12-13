namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// What a database provider reported about a violated constraint: a constraint name, a table with columns, or both.
/// </summary>
/// <param name="Kind">The kind of constraint.</param>
/// <param name="ConstraintName">The index or constraint name when the provider reports one; otherwise <see langword="null"/>.</param>
/// <param name="Schema">The schema of the table when the provider reports one; otherwise <see langword="null"/>.</param>
/// <param name="Table">
/// The table that has the constraint when the provider reports one; otherwise <see langword="null"/>. For a foreign key it is the dependent
/// table, also when a principal row could not be deleted.
/// </param>
/// <param name="Columns">The violated columns when the provider reports them; otherwise empty.</param>
public sealed record ConstraintViolation(
    ConstraintViolationKind Kind,
    string? ConstraintName,
    string? Schema,
    string? Table,
    IReadOnlyList<string> Columns);
