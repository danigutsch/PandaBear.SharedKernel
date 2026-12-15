using SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the argument checks and data source settings of the BFF PostgreSQL components, which open no connection.</summary>
public sealed class BffPostgreSqlArgumentTests : IDisposable
{
    private const string Connection = "Host=localhost;Database=bff";
    private const string Purpose = "Synthetic.UserSession:";
    private readonly NpgsqlDataSource source = NpgsqlDataSource.Create(Connection);

    /// <inheritdoc />
    public void Dispose() => source.Dispose();

    [Fact]
    public async Task A_blank_session_is_refused_before_a_connection_is_opened()
    {
        // Arrange
        var sessionLock = new PostgreSqlUserSessionLock(source, Purpose);
        Func<Task> acquire = async () => await sessionLock.Acquire(" ", TestContext.Current.CancellationToken);

        // Act
        var failure = await acquire.ShouldThrow<ArgumentException>();

        // Assert
        failure.ParamName.ShouldBe("sessionId");
    }

    [Fact]
    public void The_lock_requires_a_data_source_and_a_purpose()
    {
        // Arrange
        Action noSource = () => _ = new PostgreSqlUserSessionLock(null!, Purpose);
        Action noPurpose = () => _ = new PostgreSqlUserSessionLock(source, " ");

        // Act
        var missingSource = noSource.ShouldThrow<ArgumentNullException>();
        var purpose = noPurpose.ShouldThrow<ArgumentException>();

        // Assert
        missingSource.ParamName.ShouldBe("dataSource");
        purpose.ParamName.ShouldBe("lockKeyPurpose");
    }

    [Theory]
    [InlineData("", "tickets", "schema")]
    [InlineData("bff", " ", "table")]
    public void Blank_names_are_refused(string schema, string table, string parameter)
    {
        // Arrange
        Action create = () => _ = new PostgreSqlUserTokenCacheConcurrency(source, schema, table);

        // Act
        var failure = create.ShouldThrow<ArgumentException>();

        // Assert
        failure.ParamName.ShouldBe(parameter);
    }

    [Fact]
    public void An_identifier_longer_than_sixty_three_bytes_is_refused()
    {
        // Arrange
        Action create = () => _ = new PostgreSqlUserTokenCacheConcurrency(source, "bff", new string('t', 64));

        // Act
        var failure = create.ShouldThrow<ArgumentException>();

        // Assert
        failure.ParamName.ShouldBe("table");
    }

    [Fact]
    public void The_data_sources_require_valid_arguments()
    {
        // Arrange
        Action blankConnection = () => _ = PostgreSqlBffDataSources.CreateAdvisoryLock(" ", "name");
        Action blankName = () => _ = PostgreSqlBffDataSources.CreateTokenCache(Connection, " ", TimeSpan.FromSeconds(5));
        Action shortTimeout = () => _ = PostgreSqlBffDataSources.CreateTokenCache(Connection, "name", TimeSpan.FromMilliseconds(10));

        // Act
        var connection = blankConnection.ShouldThrow<ArgumentException>();
        var name = blankName.ShouldThrow<ArgumentException>();
        var timeout = shortTimeout.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        connection.ParamName.ShouldBe("connectionString");
        name.ParamName.ShouldBe("name");
        timeout.ParamName.ShouldBe("timeout");
    }

    [Fact]
    public void The_token_cache_data_source_bounds_commands_and_hides_parameters()
    {
        // Arrange
        using var tokenCache = PostgreSqlBffDataSources.CreateTokenCache(Connection, "token-cache", TimeSpan.FromSeconds(7));

        // Act
        var settings = new NpgsqlConnectionStringBuilder(tokenCache.ConnectionString);

        // Assert
        settings.CommandTimeout.ShouldBe(7);
        settings.Timeout.ShouldBe(7);
        settings.IncludeErrorDetail.ShouldBeFalse();
        settings.LogParameters.ShouldBeFalse();
    }
}
