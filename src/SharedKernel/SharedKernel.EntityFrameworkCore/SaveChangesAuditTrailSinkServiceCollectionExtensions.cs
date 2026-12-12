using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.AuditTrail;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Registers <see cref="SaveChangesAuditTrailSink{TDbContext, TEntry}"/> per audit entry type.</summary>
public static class SaveChangesAuditTrailSinkServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SaveChangesAuditTrailSink{TDbContext, TEntry}"/> as the singleton <see cref="IAuditTrailSink{TEntry}"/>, unless a
    /// sink for <typeparamref name="TEntry"/> is already registered.
    /// </summary>
    /// <typeparam name="TDbContext">The context that stores the entries.</typeparam>
    /// <typeparam name="TEntry">The audit entry type.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection AddSaveChangesAuditTrailSink<
        TDbContext,
        [DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors
            | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields
            | DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties
            | DynamicallyAccessedMemberTypes.Interfaces)] TEntry>(this IServiceCollection services)
        where TDbContext : DbContext
        where TEntry : class, IAuditTrailEntry
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IAuditTrailSink<TEntry>, SaveChangesAuditTrailSink<TDbContext, TEntry>>();
        return services;
    }
}
