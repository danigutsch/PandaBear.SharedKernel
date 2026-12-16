using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.AuditTrail;
using SharedKernel.EntityFrameworkCore;
using SharedKernel.Idempotency;

namespace SharedKernel.DocumentWorkflow.EntityFrameworkCore;

/// <summary>Registers the optional document workflow EF storage.</summary>
public static class DocumentWorkflowServiceCollectionExtensions
{
    /// <summary>Adds the document reader and its context model configuration, for a context that only reads documents.</summary>
    /// <typeparam name="TContext">The context that maps the workflow tables.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the collection is null.</exception>
    public static IServiceCollection AddDocumentWorkflowReader<TContext>(this IServiceCollection services)
        where TContext : DbContext =>
        services.AddDocumentWorkflowReader<TContext>(static _ => { });

    /// <summary>Adds the document reader and its context model configuration with the given storage options.</summary>
    /// <remarks>The first registration of a context decides its model; later registrations for the same context keep it.</remarks>
    /// <typeparam name="TContext">The context that maps the workflow tables.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <param name="configureStorage">Chooses whether and where the artifact body table is mapped.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the body table names are blank or longer than a PostgreSQL identifier.</exception>
    public static IServiceCollection AddDocumentWorkflowReader<TContext>(
        this IServiceCollection services, Action<DocumentWorkflowStorageOptions> configureStorage)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureStorage);
        var options = new DocumentWorkflowStorageOptions();
        configureStorage(options);
        var storage = options.Freeze();
        services.TryAddScoped<DocumentWorkflowReader<TContext>>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDbContextConfiguration<TContext>>(
            new DocumentWorkflowDbContextConfiguration<TContext>(storage)));
        return services;
    }

    /// <summary>Adds the document store, the document reader and their context model configuration.</summary>
    /// <remarks>Register an <see cref="IAuditTrailSink{TAuditTrailEntry}"/> of <see cref="DocumentLifecycleAuditEntry"/> that stages entries in the same context.</remarks>
    /// <typeparam name="TContext">The context that owns the workflow table.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the collection is null.</exception>
    public static IServiceCollection AddDocumentWorkflowStorage<TContext>(this IServiceCollection services)
        where TContext : DbContext =>
        services.AddDocumentWorkflowStorage<TContext>(static _ => { });

    /// <summary>Adds the document store, the document reader and their context model configuration with the given storage options.</summary>
    /// <remarks>
    /// When <see cref="DocumentWorkflowStorageOptions.MapArtifactBodies"/> is <see langword="false"/> the artifact store and reader are
    /// not registered; the host registers its own <see cref="IDocumentArtifactStore"/> for the body table it owns.
    /// </remarks>
    /// <typeparam name="TContext">The context that owns the workflow table.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <param name="configureStorage">Chooses whether and where the artifact body table is mapped.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <exception cref="ArgumentException">Thrown when the body table names are blank or longer than a PostgreSQL identifier.</exception>
    public static IServiceCollection AddDocumentWorkflowStorage<TContext>(
        this IServiceCollection services, Action<DocumentWorkflowStorageOptions> configureStorage)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureStorage);
        var options = new DocumentWorkflowStorageOptions();
        configureStorage(options);
        _ = services.AddDocumentWorkflowReader<TContext>(configureStorage);
        services.TryAddScoped<DocumentWorkflowStore<TContext>>();
        if (options.MapArtifactBodies)
        {
            services.TryAddScoped<DocumentArtifactReader<TContext>>();
            services.TryAddScoped<DocumentArtifactStore<TContext>>();
            services.TryAddScoped<IDocumentArtifactStore>(static provider => provider.GetRequiredService<DocumentArtifactStore<TContext>>());
        }

        return services;
    }

    /// <summary>Adds the storage and the handler for a host's generated mediator adapter.</summary>
    /// <typeparam name="TContext">The context that owns document and idempotency state.</typeparam>
    /// <typeparam name="TSource">The host's document source model.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the collection is null.</exception>
    /// <remarks>
    /// Register the context-keyed idempotency store, the finalizer, and the transactional lifecycle audit sink before resolving the handler.
    /// The host supplies the mediator adapter and its Result transaction behavior.
    /// </remarks>
    public static IServiceCollection AddDocumentFinalizationCommand<TContext, TSource>(this IServiceCollection services)
        where TContext : DbContext
        where TSource : notnull =>
        services.AddDocumentFinalizationCommand<TContext, TSource>(static _ => { });

    /// <summary>Adds the storage with the given options and the handler for a host's generated mediator adapter.</summary>
    /// <typeparam name="TContext">The context that owns document and idempotency state.</typeparam>
    /// <typeparam name="TSource">The host's document source model.</typeparam>
    /// <param name="services">The application's services.</param>
    /// <param name="configureStorage">Chooses whether and where the artifact body table is mapped.</param>
    /// <returns>The services collection.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    /// <remarks>See the overload without options for what the host registers before resolving the handler.</remarks>
    public static IServiceCollection AddDocumentFinalizationCommand<TContext, TSource>(
        this IServiceCollection services, Action<DocumentWorkflowStorageOptions> configureStorage)
        where TContext : DbContext
        where TSource : notnull
    {
        ArgumentNullException.ThrowIfNull(services);
        _ = services.AddDocumentWorkflowStorage<TContext>(configureStorage);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped(static provider => new FinalizeDocumentRevisionHandler<TContext, TSource>(
            provider.GetRequiredService<TContext>(),
            provider.GetRequiredService<DocumentWorkflowStore<TContext>>(),
            provider.GetRequiredService<DocumentFinalizer<TSource>>(),
            provider.GetRequiredKeyedService<IIdempotencyStore>(typeof(TContext)),
            provider.GetRequiredService<TimeProvider>()));
        return services;
    }
}
