namespace SharedKernel.Npgsql.Testing;

/// <summary>The failure of <see cref="PostgreSqlCatalogSnapshot.AssertMatches"/>, whose message lists every structural difference.</summary>
public sealed class PostgreSqlCatalogMismatchException : Exception
{
    /// <summary>Creates the exception without a report.</summary>
    public PostgreSqlCatalogMismatchException()
    {
    }

    /// <summary>Creates the exception with the difference report.</summary>
    /// <param name="message">The difference report.</param>
    public PostgreSqlCatalogMismatchException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with the difference report and the failure that caused it.</summary>
    /// <param name="message">The difference report.</param>
    /// <param name="innerException">The failure that caused the mismatch.</param>
    public PostgreSqlCatalogMismatchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
