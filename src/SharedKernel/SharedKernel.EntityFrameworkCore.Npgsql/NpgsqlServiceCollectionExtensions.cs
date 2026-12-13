using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.EntityFrameworkCore.Npgsql;

/// <summary>Registers PostgreSQL support services.</summary>
public static class NpgsqlServiceCollectionExtensions
{
    /// <summary>Registers <see cref="NpgsqlConstraintViolationParser"/> as the <see cref="IConstraintViolationParser"/> unless one is registered.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddNpgsqlConstraintViolationParser(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IConstraintViolationParser, NpgsqlConstraintViolationParser>();
        return services;
    }
}
