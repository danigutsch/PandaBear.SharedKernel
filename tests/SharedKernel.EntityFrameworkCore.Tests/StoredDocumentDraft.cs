using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A release document lineage with its first draft, created in a fresh in-memory workflow store and not yet approved.</summary>
internal sealed class StoredDocumentDraft : IAsyncDisposable
{
    private readonly InMemoryDocumentArtifactScenario scenario;

    private StoredDocumentDraft(InMemoryDocumentArtifactScenario scenario, ReleaseDocumentSource source, DocumentLineage lineage, long createdVersion)
    {
        this.scenario = scenario;
        Source = source;
        Lineage = lineage;
        Revision = lineage.Revisions[0];
        CreatedVersion = createdVersion;
    }

    /// <summary>Gets the source that generated the draft.</summary>
    public ReleaseDocumentSource Source { get; }

    /// <summary>Gets the lineage, which the caller changes and saves.</summary>
    public DocumentLineage Lineage { get; }

    /// <summary>Gets the first revision of the lineage, as it was when the lineage was created.</summary>
    public DocumentRevision Revision { get; }

    /// <summary>Gets the version the store assigned when it created the lineage.</summary>
    public long CreatedVersion { get; }

    /// <summary>Generates a lineage and stores it.</summary>
    /// <param name="ct">Cancels the generation and the save.</param>
    /// <exception cref="InvalidOperationException">The lineage could not be generated or stored.</exception>
    public static async Task<StoredDocumentDraft> Created(CancellationToken ct)
    {
        var source = new ReleaseDocumentSource();
        var scenario = new InMemoryDocumentArtifactScenario();
        var lineage = await Generate(source, ct);
        var created = await scenario.Run(async provider => await provider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowStorageTestContext>>().Create(lineage, ct));
        if (!created.IsSuccess)
        {
            await scenario.DisposeAsync();
            throw new InvalidOperationException($"The draft could not be stored: {created.Status}.");
        }

        return new StoredDocumentDraft(scenario, source, lineage, created.Value.Version);
    }

    /// <summary>Invokes an operation in a fresh scope of the store.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation.</param>
    public async ValueTask<T> Run<T>(Func<IServiceProvider, ValueTask<T>> operation) => await scenario.Run(operation);

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await scenario.DisposeAsync();
}
