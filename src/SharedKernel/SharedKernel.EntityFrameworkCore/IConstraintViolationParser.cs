using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// Recognizes violations of keys, unique indexes and foreign keys of one database provider. Implementations hold all provider-specific
/// knowledge.
/// </summary>
public interface IConstraintViolationParser
{
    /// <summary>Tries to read a constraint violation from a failed save.</summary>
    /// <param name="exception">The exception thrown by the save.</param>
    /// <param name="violation">The violation details when the exception is a violation that the provider identifies.</param>
    /// <returns><see langword="true"/> when the exception is a violation of a key, a unique index or a foreign key.</returns>
    bool TryParse(DbUpdateException exception, [NotNullWhen(true)] out ConstraintViolation? violation);
}
