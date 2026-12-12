using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// Resolves an unkeyed service from registrations keyed by their <see cref="DbContext"/> type: the explicitly chosen context, or
/// the only registered one. Several contexts without a choice fail instead of silently binding whichever registered first.
/// </summary>
/// <remarks>
/// A provider package registers its service keyed by <c>typeof(TContext)</c>, then calls
/// <see cref="AddContextKeyedDefault{TService, TContext}"/> for each context and offers its own call that wraps
/// <see cref="ChooseContextKeyedDefault{TService, TContext}"/>.
/// </remarks>
public static class ContextKeyedDefaultServiceCollectionExtensions
{
    /// <summary>
    /// Records <typeparamref name="TContext"/> as a context that registers <typeparamref name="TService"/>, and registers a scoped,
    /// unkeyed <typeparamref name="TService"/> that resolves the keyed service of the default context. A single registered context
    /// needs no explicit choice.
    /// </summary>
    /// <typeparam name="TService">The service registered with <c>typeof(TContext)</c> as its key.</typeparam>
    /// <typeparam name="TContext">The context that registers the service.</typeparam>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="chooseCall">The registration call that chooses the default context, named in resolution errors.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="chooseCall"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="chooseCall"/> is empty or white space.</exception>
    public static IServiceCollection AddContextKeyedDefault<TService, TContext>(this IServiceCollection services, string chooseCall)
        where TService : class
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(chooseCall);

        ContextKeyedDefault<TService>.Register(services, typeof(TContext), chooseCall);
        return services;
    }

    /// <summary>
    /// Chooses <typeparamref name="TContext"/> as the context whose <typeparamref name="TService"/> is resolved without a key, which
    /// takes precedence when several contexts register the service.
    /// </summary>
    /// <typeparam name="TService">The service registered with <c>typeof(TContext)</c> as its key.</typeparam>
    /// <typeparam name="TContext">The context whose service becomes the unkeyed default.</typeparam>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static IServiceCollection ChooseContextKeyedDefault<TService, TContext>(this IServiceCollection services)
        where TService : class
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        ContextKeyedDefault<TService>.Choose(services, typeof(TContext));
        return services;
    }
}
