using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>
/// Resolves the unkeyed service for context-keyed registrations: the explicitly chosen context, or the only
/// registered context. Several contexts without a choice fail instead of silently binding the first.
/// </summary>
/// <typeparam name="TService">The context-keyed service type.</typeparam>
internal static class ContextKeyedDefault<TService>
    where TService : class
{
    /// <summary>Records the context type as a candidate for the service and registers a scoped default that resolves it, so a single registered context needs no explicit choice.</summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="contextType">The context type that registers the service.</param>
    /// <param name="chooseCall">The registration call that chooses the default context, named in resolution errors.</param>
    public static void Register(IServiceCollection services, Type contextType, string chooseCall)
    {
        services.AddSingleton(new Registration(contextType));
        services.TryAddScoped(serviceProvider => Resolve(serviceProvider, chooseCall));
    }

    /// <summary>Records the context type as the explicit default for the service, which takes precedence when several contexts are registered.</summary>
    public static void Choose(IServiceCollection services, Type contextType) =>
        services.AddSingleton(new Choice(contextType));

    private static TService Resolve(IServiceProvider serviceProvider, string chooseCall)
    {
        var registered = serviceProvider.GetServices<Registration>().Select(item => item.ContextType).Distinct().ToArray();
        var chosen = serviceProvider.GetServices<Choice>().Select(item => item.ContextType).Distinct().ToArray();
        if (chosen.Length > 1)
        {
            throw new InvalidOperationException(
                $"Several default contexts were chosen for {typeof(TService).Name}: {Names(chosen)}. Call {chooseCall} once.");
        }

        var context = chosen.Length == 1
            ? chosen[0]
            : registered.Length == 1
                ? registered[0]
                : throw new InvalidOperationException(
                    $"{typeof(TService).Name} is registered for several contexts ({Names(registered)}) and none is the default. " +
                    $"Resolve it by its context key, or call {chooseCall}.");
        if (!registered.Contains(context))
        {
            throw new InvalidOperationException(
                $"{context.Name} was chosen as the default {typeof(TService).Name} context but has no {typeof(TService).Name} registration.");
        }

        return serviceProvider.GetRequiredKeyedService<TService>(context);
    }

    private static string Names(IEnumerable<Type> contexts) => string.Join(", ", contexts.Select(context => context.Name));

    /// <summary>Marks a context as having a registration of the service.</summary>
    /// <param name="ContextType">The registered database context type.</param>
    private sealed record Registration(Type ContextType);

    /// <summary>Marks a context as the explicitly chosen default.</summary>
    /// <param name="ContextType">The chosen database context type.</param>
    private sealed record Choice(Type ContextType);
}
