using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AuditTrail;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Provides fresh units of work over an in-memory database for the document artifact store and reader.</summary>
internal sealed class InMemoryDocumentArtifactScenario : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    /// <summary>Registers the workflow storage, the artifact store and an in-memory context.</summary>
    public InMemoryDocumentArtifactScenario()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddNpgsqlConstraintViolationParser();
        services.AddSingleton<ReleaseDocumentAuditFailure>();
        services.AddScoped<IAuditTrailSink<DocumentLifecycleAuditEntry>, ReleaseDocumentAuditSink<DocumentWorkflowStorageTestContext>>();
        services.AddDocumentWorkflowStorage<DocumentWorkflowStorageTestContext>();
        services.AddDbContext<DocumentWorkflowStorageTestContext>(options => options.UseInMemoryDatabase(databaseName));
        provider = services.BuildServiceProvider();
    }

    /// <summary>Invokes an operation in a fresh scope.</summary>
    public async ValueTask<T> Run<T>(Func<IServiceProvider, ValueTask<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await provider.DisposeAsync();
}
