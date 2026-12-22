using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using SharedKernel.AuditTrail;
using SharedKernel.DispositionHold;
using SharedKernel.DispositionHold.EntityFrameworkCore;
using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore.Npgsql;
using SharedKernel.Idempotency.EntityFrameworkCore;
using SharedKernel.Mediator;
using SharedKernel.Npgsql;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Provides fresh units of work for the neutral document workflow tests.</summary>
internal sealed class PostgreSqlDocumentWorkflowScenario : IAsyncDisposable
{
    /// <summary>The hold scope kind under which the test host places holds on lineages.</summary>
    public const string HoldKind = "document-lineage";

    private const string BodySchema = "document_bodies_test";
    private const string BodyTable = "bodies";

    private readonly PostgreSqlTestDatabaseLease database;
    private readonly NpgsqlDataSource dataSource;
    private readonly ServiceProvider provider;
    private readonly DocumentWorkflowSaveGate gate;

    private PostgreSqlDocumentWorkflowScenario(
        PostgreSqlTestDatabaseLease database, NpgsqlDataSource dataSource, ServiceProvider provider, DocumentWorkflowSaveGate gate)
    {
        this.database = database;
        this.dataSource = dataSource;
        this.provider = provider;
        this.gate = gate;
    }

    /// <summary>Gets the integrity mapping of the revisions table against the test body table.</summary>
    public static PostgreSqlArtifactIntegrityMapping IntegrityMapping { get; } = new(
        DocumentWorkflowSchema.Schema, DocumentWorkflowSchema.RevisionsTable, DocumentWorkflowSchema.RevisionIdColumn,
        DocumentWorkflowSchema.FinalizedAtColumn, DocumentWorkflowSchema.ArtifactLengthColumn, DocumentWorkflowSchema.ArtifactSha256Column,
        BodySchema, BodyTable, "RevisionId", "Content");

    /// <summary>Creates an isolated database and maps the document workflow.</summary>
    public static async ValueTask<PostgreSqlDocumentWorkflowScenario> Create(
        PostgreSqlFixture fixture,
        CancellationToken ct,
        DocumentFinalizer<string>? finalizer = null,
        DateTimeOffset? utcNow = null)
    {
        var database = await fixture.CreateIsolatedDatabase(ct);
        NpgsqlDataSource? dataSource = null;
        ServiceProvider? provider = null;
        try
        {
            dataSource = database.CreateDataSource(nameof(PostgreSqlDocumentWorkflowScenario));
            var services = new ServiceCollection();
            services.AddNpgsqlConstraintViolationParser();
            services.AddSingleton<ReleaseDocumentAuditFailure>();
            services.AddScoped<IAuditTrailSink<DocumentLifecycleAuditEntry>, ReleaseDocumentAuditSink<DocumentWorkflowTestContext>>();
            services.AddDocumentWorkflowStorage<DocumentWorkflowTestContext>();
            services.AddDispositionHolds<DocumentWorkflowTestContext>();
            services.AddIdempotencyStore<DocumentWorkflowTestContext>();
            if (finalizer is not null)
            {
                services.AddSingleton(finalizer);
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(utcNow ?? DateTimeOffset.UnixEpoch));
                services.AddDocumentFinalizationCommand<DocumentWorkflowTestContext, string>();
                services.AddMediator();
            }

            var gate = new DocumentWorkflowSaveGate();
            services.AddDbContext<DocumentWorkflowTestContext>(options => options.UseNpgsql(dataSource).AddInterceptors(gate));
            provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
            await context.Database.EnsureCreatedAsync(ct);
            return new PostgreSqlDocumentWorkflowScenario(database, dataSource, provider, gate);
        }
        catch (Exception creationFailure)
        {
            await PostgreSqlScenarioCleanup.DisposeResources(creationFailure, provider, dataSource, database);
            throw;
        }
    }

    /// <summary>Invokes an operation with a fresh document store.</summary>
    public async ValueTask<T> Run<T>(Func<DocumentWorkflowStore<DocumentWorkflowTestContext>, ValueTask<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowTestContext>>());
    }

    /// <summary>Invokes an operation with a fresh document reader.</summary>
    public async ValueTask<T> Read<T>(Func<DocumentWorkflowReader<DocumentWorkflowTestContext>, ValueTask<T>> operation)
    {
        await using var scope = provider.CreateAsyncScope();
        return await operation(scope.ServiceProvider.GetRequiredService<DocumentWorkflowReader<DocumentWorkflowTestContext>>());
    }

    /// <summary>Generates a lineage from the source and stores it as a new draft.</summary>
    /// <param name="source">The source that generates the draft.</param>
    /// <param name="ct">Cancels the generation and the save.</param>
    /// <exception cref="InvalidOperationException">The store did not create the lineage.</exception>
    public async ValueTask<StoredLineage> CreatedLineage(ReleaseDocumentSource source, CancellationToken ct)
    {
        var lineage = await ReleaseDocumentFinalizationSetup.Generate(source, ct);
        var created = await Run(async store => await store.Create(lineage, ct));
        return created.IsSuccess
            ? new StoredLineage(lineage, created.Value.Version)
            : throw new InvalidOperationException($"The lineage could not be created: {created.Status}.");
    }

    /// <summary>Generates a lineage from the source and stores it with its first revision approved and sealed.</summary>
    /// <param name="source">The source that generates the draft.</param>
    /// <param name="ct">Cancels the generation and the saves.</param>
    public async ValueTask<StoredLineage> SealedLineage(ReleaseDocumentSource source, CancellationToken ct)
    {
        var lineage = await ReleaseDocumentFinalizationSetup.Generate(source, ct);
        var version = await ReleaseDocumentFinalizationSetup.PersistSealed(this, lineage, ct);
        return new StoredLineage(lineage, version);
    }

    /// <summary>Stages the body of a revision with the store and saves the lineage in the same unit of work.</summary>
    public async ValueTask<Result<PersistedDocumentLineage>> SaveWithBody(
        DocumentLineage lineage, long version, Guid revisionId, byte[] content, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var handle = await scope.ServiceProvider.GetRequiredService<DocumentArtifactStore<DocumentWorkflowTestContext>>()
            .Write(revisionId, content, ct);
        if (!handle.IsSuccess)
        {
            throw new InvalidOperationException($"The body could not be staged: {handle.Status}.");
        }

        return await scope.ServiceProvider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowTestContext>>().Save(lineage, version, ct);
    }

    /// <summary>
    /// Holds the first writer after it staged the body of a revision while a second writer seals and commits the same body, so the first
    /// writer finds no body when it stages and loses on the body key when it saves.
    /// </summary>
    public async ValueTask<(Result<PersistedDocumentLineage> Lost, Result<PersistedDocumentLineage> Won)> RaceBodies(
        DocumentLineage lineage, long version, Guid revisionId, byte[] content, CancellationToken ct)
    {
        gate.Arm();
        var waiting = SaveWithBody(lineage, version, revisionId, content, ct).AsTask();
        Result<PersistedDocumentLineage> winner;
        try
        {
            await gate.Entered.WaitAsync(TimeSpan.FromSeconds(10), ct);
            winner = await SaveWithBody(lineage, version, revisionId, content, ct);
        }
        finally
        {
            gate.Release();
        }

        return (await waiting, winner);
    }

    /// <summary>Reads the verified bytes of a finalized revision from a fresh scope.</summary>
    public async ValueTask<byte[]?> ReadFinalizedBody(Guid revisionId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DocumentArtifactReader<DocumentWorkflowTestContext>>().ReadFinalized(revisionId, ct);
    }

    /// <summary>Stores a host row that belongs to the lineage and revision.</summary>
    public async Task Shelve(DocumentShelfMark mark, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
        context.Add(mark);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>Reads the revisions that still have a host row.</summary>
    public async Task<Guid[]> ReadShelvedRevisions(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>().Set<DocumentShelfMark>().AsNoTracking()
            .Select(static mark => mark.RevisionId).Order().ToArrayAsync(ct);
    }

    /// <summary>Dispatches the command through the generated mediator and transaction behavior.</summary>
    public async ValueTask<Result<DocumentFinalizationReceipt>> Finalize(DocumentFinalizationRequest request, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new FinalizeDocumentRevisionCommand(request), ct);
    }

    /// <summary>Invokes the finalization handler outside a transaction, as a misconfigured host does.</summary>
    public async Task FinalizeWithoutTransaction(DocumentFinalizationRequest request, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        _ = await scope.ServiceProvider.GetRequiredService<FinalizeDocumentRevisionHandler<DocumentWorkflowTestContext, string>>()
            .Handle(request, ct);
    }

    /// <summary>Reads committed lifecycle audit entries in insertion order from a fresh scope.</summary>
    public async ValueTask<DocumentLifecycleAuditEntry[]> ReadAudit(CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
        return await context.Set<DocumentLifecycleAuditEntry>().AsNoTracking()
            .OrderBy(static entry => EF.Property<long>(entry, "AuditId")).ToArrayAsync(ct);
    }

    /// <summary>Injects an exception into the next audit append.</summary>
    public void FailNextAudit() => provider.GetRequiredService<ReleaseDocumentAuditFailure>().Arm();

    /// <summary>Places and commits a hold on a lineage.</summary>
    public async Task PlaceHold(Guid lineageId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await scope.ServiceProvider.GetRequiredService<IDispositionHoldStore>()
            .Add(DispositionHoldTestData.Place(DocumentLineageHoldScope.For(HoldKind, lineageId)), ct);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>Purges expired drafts in a committed transaction, as a host retention job does.</summary>
    public async ValueTask<Result<DocumentDraftPurgeResult>> Purge(DateTimeOffset now, int batchSize, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var result = await scope.ServiceProvider.GetRequiredService<DocumentWorkflowStore<DocumentWorkflowTestContext>>().PurgeExpiredDrafts(
            now, batchSize, scope.ServiceProvider.GetRequiredService<IDispositionHoldGuard>(), HoldKind,
            new DocumentOperationContext("retention-job", "purge-1", now), ct);
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(ct);
        }

        return result;
    }

    /// <summary>Holds the first save while a second writer commits from the same observed version.</summary>
    public async ValueTask<(Result<PersistedDocumentLineage> Lost, Result<PersistedDocumentLineage> Won)> Race(
        DocumentLineage first, DocumentLineage second, long version, CancellationToken ct)
    {
        gate.Arm();
        var waiting = Run(async store => await store.Save(first, version, ct)).AsTask();
        Result<PersistedDocumentLineage> winner;
        try
        {
            await gate.Entered.WaitAsync(TimeSpan.FromSeconds(10), ct);
            winner = await Run(async store => await store.Save(second, version, ct));
        }
        finally
        {
            gate.Release();
        }

        return (await waiting, winner);
    }

    /// <summary>Holds a purge at its save while another writer commits a change of the same lineage.</summary>
    public async ValueTask<(Result<DocumentDraftPurgeResult> Purge, Result<PersistedDocumentLineage> Writer)> RacePurge(
        DateTimeOffset now, DocumentLineage changed, long version, CancellationToken ct)
    {
        gate.Arm();
        var waiting = Purge(now, 10, ct).AsTask();
        Result<PersistedDocumentLineage> writer;
        try
        {
            await gate.Entered.WaitAsync(TimeSpan.FromSeconds(10), ct);
            writer = await Run(async store => await store.Save(changed, version, ct));
        }
        finally
        {
            gate.Release();
        }

        return (await waiting, writer);
    }

    /// <summary>Loads a lineage after a storage change that is rolled back afterwards.</summary>
    public async ValueTask<Result<PersistedDocumentLineage>> LoadAfter(FormattableString change, Guid lineageId, CancellationToken ct)
    {
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowTestContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await context.Database.ExecuteSqlAsync(change, ct);
        return await scope.ServiceProvider.GetRequiredService<DocumentWorkflowReader<DocumentWorkflowTestContext>>().Load(lineageId, ct);
    }

    /// <summary>Returns the lineage row to an earlier version, as a partial restore of the database does.</summary>
    public async Task RewindVersion(Guid lineageId, long version, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""UPDATE document_workflow.lineages SET "Version" = $1 WHERE "Id" = $2;""");
        command.Parameters.Add(new NpgsqlParameter { Value = version });
        command.Parameters.Add(new NpgsqlParameter { Value = lineageId });
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Sets unrecognized or malformed payload data on the test revisions.</summary>
    public async Task CorruptPayload(bool futureVersion, CancellationToken ct)
    {
        var sql = futureVersion
            ? """UPDATE document_workflow.revisions SET "PayloadVersion" = 999;"""
            : """UPDATE document_workflow.revisions SET "Payload" = 'invalid-json';""";
        await using var command = dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Stores artifact bodies in a host-owned body table and reads the integrity report of the revisions.</summary>
    public async Task<IReadOnlyList<PostgreSqlArtifactIntegrityResult>> ReadIntegrity(
        IReadOnlyDictionary<Guid, byte[]> bodies, CancellationToken ct)
    {
        await using (var create = dataSource.CreateCommand(
            $"""CREATE SCHEMA {BodySchema}; CREATE TABLE {BodySchema}.{BodyTable} ("RevisionId" uuid PRIMARY KEY, "Content" bytea NOT NULL);"""))
        {
            await create.ExecuteNonQueryAsync(ct);
        }

        foreach (var (revisionId, content) in bodies)
        {
            await using var insert = dataSource.CreateCommand($"""INSERT INTO {BodySchema}.{BodyTable} VALUES ($1, $2);""");
            insert.Parameters.Add(new NpgsqlParameter { Value = revisionId });
            insert.Parameters.Add(new NpgsqlParameter { Value = content });
            await insert.ExecuteNonQueryAsync(ct);
        }

        return await PostgreSqlArtifactIntegrity.ReadPage(dataSource, IntegrityMapping, null, 100, ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() =>
        await PostgreSqlScenarioCleanup.DisposeResources(null, provider, dataSource, database);
}
