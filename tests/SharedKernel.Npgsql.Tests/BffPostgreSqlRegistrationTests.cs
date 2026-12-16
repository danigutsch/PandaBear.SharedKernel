using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AspNetCore.Authentication.Bff;
using SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the registration of the BFF PostgreSQL coordination, which opens no connection.</summary>
public sealed class BffPostgreSqlRegistrationTests
{
    private const string Connection = "Host=localhost;Database=bff";

    [Fact]
    public async Task Registration_adds_the_lock_and_the_cache_concurrency_on_separate_named_data_sources()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddPostgreSqlBffCoordination(Connection, options =>
        {
            options.LockKeyPurpose = "Synthetic.UserSession:";
            options.Schema = "security";
            options.Table = "user_token_cache";
            options.AdvisoryLockDataSourceName = "lock-source";
            options.TokenCacheDataSourceName = "cache-source";
        });
        await using var provider = services.BuildServiceProvider();

        // Act
        var sessionLock = provider.GetRequiredService<IUserSessionLock>();
        var cacheConcurrency = provider.GetRequiredService<IUserTokenCacheConcurrency>();
        var lockSource = provider.GetRequiredKeyedService<NpgsqlDataSource>("lock-source");
        var cacheSource = provider.GetRequiredKeyedService<NpgsqlDataSource>("cache-source");

        // Assert
        sessionLock.ShouldBeOfType<PostgreSqlUserSessionLock>();
        cacheConcurrency.ShouldBeOfType<PostgreSqlUserTokenCacheConcurrency>();
        lockSource.ShouldNotBeSameAs(cacheSource);
        cacheSource.ConnectionString.ShouldContain("Command Timeout=5", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registration_uses_the_default_data_source_names_and_timeout()
    {
        // Arrange
        var options = new PostgreSqlBffOptions();
        var services = new ServiceCollection();
        services.AddPostgreSqlBffCoordination(Connection, configured =>
        {
            configured.LockKeyPurpose = "Synthetic.UserSession:";
            configured.Schema = "security";
            configured.Table = "user_token_cache";
        });
        await using var provider = services.BuildServiceProvider();

        // Act
        var lockSource = provider.GetRequiredKeyedService<NpgsqlDataSource>(options.AdvisoryLockDataSourceName);
        var cacheSource = provider.GetRequiredKeyedService<NpgsqlDataSource>(options.TokenCacheDataSourceName);

        // Assert
        options.AdvisoryLockDataSourceName.ShouldBe("bff-advisory-lock");
        options.TokenCacheDataSourceName.ShouldBe("bff-token-cache");
        options.TokenCacheTimeout.ShouldBe(TimeSpan.FromSeconds(5));
        lockSource.ShouldNotBeSameAs(cacheSource);
    }

    [Theory]
    [InlineData(null, "security", "tokens", "LockKeyPurpose")]
    [InlineData("purpose", " ", "tokens", "Schema")]
    [InlineData("purpose", "security", "", "Table")]
    public void A_missing_required_option_is_refused_by_name(string? purpose, string? schema, string? table, string parameter)
    {
        // Arrange
        Action register = () => new ServiceCollection().AddPostgreSqlBffCoordination(Connection, options =>
        {
            options.LockKeyPurpose = purpose;
            options.Schema = schema;
            options.Table = table;
        });

        // Act
        var failure = register.ShouldThrow<ArgumentException>();

        // Assert
        failure.ParamName.ShouldBe(parameter);
    }

    [Fact]
    public void The_lock_and_the_cache_data_sources_cannot_share_a_name()
    {
        // Arrange
        Action register = () => new ServiceCollection().AddPostgreSqlBffCoordination(Connection, options =>
        {
            options.LockKeyPurpose = "purpose";
            options.Schema = "security";
            options.Table = "tokens";
            options.AdvisoryLockDataSourceName = "shared";
            options.TokenCacheDataSourceName = "shared";
        });

        // Act
        var failure = register.ShouldThrow<ArgumentException>();

        // Assert
        failure.ParamName.ShouldBe("configure");
    }

    [Fact]
    public void Registration_requires_its_arguments()
    {
        // Arrange
        Action noServices = () => PostgreSqlBffServiceCollectionExtensions.AddPostgreSqlBffCoordination(null!, Connection, _ => { });
        Action blankConnection = () => new ServiceCollection().AddPostgreSqlBffCoordination(" ", _ => { });
        Action noConfigure = () => new ServiceCollection().AddPostgreSqlBffCoordination(Connection, null!);

        // Act
        var services = noServices.ShouldThrow<ArgumentNullException>();
        var connection = blankConnection.ShouldThrow<ArgumentException>();
        var configure = noConfigure.ShouldThrow<ArgumentNullException>();

        // Assert
        services.ParamName.ShouldBe("services");
        connection.ParamName.ShouldBe("connectionString");
        configure.ParamName.ShouldBe("configure");
    }

    [Fact]
    public void The_advisory_lock_data_source_keeps_the_given_connection_settings()
    {
        // Arrange & Act
        using var lockSource = PostgreSqlBffDataSources.CreateAdvisoryLock(Connection, "lock-source");

        // Assert
        new NpgsqlConnectionStringBuilder(lockSource.ConnectionString).Database.ShouldBe("bff");
    }
}
