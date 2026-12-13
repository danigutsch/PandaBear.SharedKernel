using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A parser that never recognizes a violation, standing in for an application's own registration.</summary>
internal sealed class FixedTestParser : IConstraintViolationParser
{
    /// <inheritdoc />
    public bool TryParse(DbUpdateException exception, [NotNullWhen(true)] out ConstraintViolation? violation)
    {
        violation = null;
        return false;
    }
}
