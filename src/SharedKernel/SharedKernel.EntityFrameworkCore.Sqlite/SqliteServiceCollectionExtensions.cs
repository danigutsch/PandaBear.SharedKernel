using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.EntityFrameworkCore.Sqlite;

/// <summary>Registers SQLite support services.</summary>
public static class SqliteServiceCollectionExtensions
{
    /// <summary>Registers <see cref="SqliteConstraintViolationParser"/> as the <see cref="IConstraintViolationParser"/> unless one is already registered.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSqliteConstraintViolationParser(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IConstraintViolationParser, SqliteConstraintViolationParser>();
        return services;
    }
}
