using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

/// <summary>Registers the PostgreSQL implementations of the BFF coordination contracts.</summary>
public static class PostgreSqlBffServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="PostgreSqlUserSessionLock"/> as the <see cref="IUserSessionLock"/> and
    /// <see cref="PostgreSqlUserTokenCacheConcurrency"/> as the <see cref="IUserTokenCacheConcurrency"/>, each on a data source of its
    /// own that the container disposes. Call it before <c>AddUserTokenManagement</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The security database connection string.</param>
    /// <param name="configure">Names the lock purpose and the cache table.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A required option or the connection string is blank.</exception>
    public static IServiceCollection AddPostgreSqlBffCoordination(
        this IServiceCollection services, string connectionString, Action<PostgreSqlBffOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new PostgreSqlBffOptions();
        configure(options);
        var purpose = Required(options.LockKeyPurpose, nameof(options.LockKeyPurpose));
        var schema = Required(options.Schema, nameof(options.Schema));
        var table = Required(options.Table, nameof(options.Table));
        if (string.Equals(options.AdvisoryLockDataSourceName, options.TokenCacheDataSourceName, StringComparison.Ordinal))
        {
            throw new ArgumentException("The lock and token cache data sources need different names.", nameof(configure));
        }

        services.AddKeyedSingleton(
            options.AdvisoryLockDataSourceName,
            (_, _) => PostgreSqlBffDataSources.CreateAdvisoryLock(connectionString, options.AdvisoryLockDataSourceName));
        services.AddKeyedSingleton(
            options.TokenCacheDataSourceName,
            (_, _) => PostgreSqlBffDataSources.CreateTokenCache(connectionString, options.TokenCacheDataSourceName, options.TokenCacheTimeout));
        services.AddSingleton<IUserSessionLock>(provider => new PostgreSqlUserSessionLock(
            provider.GetRequiredKeyedService<NpgsqlDataSource>(options.AdvisoryLockDataSourceName), purpose));
        services.AddSingleton<IUserTokenCacheConcurrency>(provider => new PostgreSqlUserTokenCacheConcurrency(
            provider.GetRequiredKeyedService<NpgsqlDataSource>(options.TokenCacheDataSourceName), schema, table));
        return services;
    }

    private static string Required(string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"The {name} option is required.", name) : value;
}
