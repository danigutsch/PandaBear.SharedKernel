using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Sqlite.Tests.Integration;

/// <summary>A parser that reports a fixed violation for every exception, to test rule matching in isolation.</summary>
/// <param name="reported">The violation to report.</param>
public sealed class FixedConstraintViolationParser(ConstraintViolation reported) : IConstraintViolationParser
{
    /// <inheritdoc />
    public bool TryParse(DbUpdateException exception, [NotNullWhen(true)] out ConstraintViolation? violation)
    {
        violation = reported;
        return true;
    }
}
