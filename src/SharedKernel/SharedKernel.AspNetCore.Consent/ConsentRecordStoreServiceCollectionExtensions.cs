using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Registers where the decisions of visitors are recorded.</summary>
public static class ConsentRecordStoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TStore" /> as the singleton <see cref="IConsentRecordStore" />, unless one is already registered.
    /// With a store, each decision at the consent endpoints writes one <see cref="ConsentRecord" /> and the consent cookie carries the
    /// record's id. Without one, nothing is recorded.
    /// </summary>
    /// <typeparam name="TStore">The store.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The application chooses where the records are kept, for how long and on which legal basis, and names that processing in its
    /// privacy notice: a record is personal data although it holds no IP address, user agent or account identifier.
    /// </remarks>
    public static IServiceCollection AddConsentRecordStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>(this IServiceCollection services)
        where TStore : class, IConsentRecordStore
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IConsentRecordStore, TStore>();
        return services;
    }
}
