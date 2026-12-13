using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Npgsql;

/// <summary>
/// Recognizes PostgreSQL violations of keys, unique indexes and foreign keys: a <see cref="PostgresException"/> with SQLSTATE <c>23505</c>
/// (<see cref="PostgresErrorCodes.UniqueViolation"/>), <c>23503</c> (<see cref="PostgresErrorCodes.ForeignKeyViolation"/>) or <c>23001</c>
/// (<see cref="PostgresErrorCodes.RestrictViolation"/>, a referenced row that <c>ON DELETE RESTRICT</c> keeps) anywhere in the
/// inner-exception chain. PostgreSQL names the violated constraint, which is the index name for a unique index, with its table and schema,
/// so those are what it reports; the columns are only in the error detail, which Npgsql hides unless <c>Include Error Detail</c> is set, so
/// they are not read.
/// </summary>
public sealed class NpgsqlConstraintViolationParser : IConstraintViolationParser
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    public bool TryParse(DbUpdateException exception, [NotNullWhen(true)] out ConstraintViolation? violation)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { ConstraintName: { Length: > 0 } constraint } postgres && GetKind(postgres.SqlState) is { } kind)
            {
                violation = new ConstraintViolation(kind, constraint, postgres.SchemaName, postgres.TableName, []);
                return true;
            }
        }

        violation = null;
        return false;
    }

    private static ConstraintViolationKind? GetKind(string sqlState) => sqlState switch
    {
        PostgresErrorCodes.UniqueViolation => ConstraintViolationKind.Unique,
        PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation => ConstraintViolationKind.ForeignKey,
        _ => null,
    };
}
