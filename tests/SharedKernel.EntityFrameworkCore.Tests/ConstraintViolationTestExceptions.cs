using Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Builds the provider exceptions the constraint-violation parser reads, without a database.</summary>
internal static class ConstraintViolationTestExceptions
{
    /// <summary>Creates a PostgreSQL error as the server would report it for a table in the schema <c>sales</c>.</summary>
    /// <param name="sqlState">The SQLSTATE.</param>
    /// <param name="constraintName">The violated constraint, or <see langword="null"/>.</param>
    /// <param name="tableName">The table.</param>
    /// <returns>The exception.</returns>
    internal static PostgresException Postgres(string sqlState, string? constraintName, string tableName) =>
        new(
            messageText: "constraint violated",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: sqlState,
            schemaName: "sales",
            tableName: tableName,
            constraintName: constraintName);
}
