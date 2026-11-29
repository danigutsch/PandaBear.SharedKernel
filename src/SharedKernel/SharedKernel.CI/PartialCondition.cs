namespace SharedKernel.CI;

/// <summary>A changed line whose conditions the tests do not all cover.</summary>
/// <param name="Line">The line number.</param>
/// <param name="Covered">The covered conditions of the line.</param>
/// <param name="Total">The conditions of the line.</param>
internal readonly record struct PartialCondition(int Line, int Covered, int Total);
