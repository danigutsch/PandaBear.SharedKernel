# SharedKernel.DocumentWorkflow.EntityFrameworkCore

Persists document lineages in an EF Core context. Register
`AddDocumentWorkflowStorage<TContext>()`, the database provider's
`IConstraintViolationParser`, and an `IAuditTrailSink<DocumentLifecycleAuditEntry>` that
stages entries in the same context. Apply the context's model configurations and
generate a consumer migration for the `document_workflow.lineages` and
`document_workflow.revisions` tables.

## Storage

A lineage row holds the source, the highest revision, the highest finalized
revision, the regeneration requirement and the `Version` concurrency token. Each
revision row is keyed by the revision identity and stores its lifecycle status,
provenance, `CreatedAt`, `UpdatedAt`, `RetentionExpiresAt`, `FinalizedAt`, void
reason and artifact provenance in relational columns: handle, safe name, length,
lowercase SHA-256, media type, renderer version and retention policy. A versioned
JSON payload holds the content sections, staff overrides and review evidence.
`DocumentWorkflowSchema` names the schema, tables and integrity columns, so a
PostgreSQL host can pass them to `PostgreSqlArtifactIntegrityMapping` from
`SharedKernel.Npgsql` together with its own artifact body table.

Host tables that hold rows per lineage or revision reference the workflow tables
with `BelongsToDocumentLineage` and `BelongsToDocumentRevision` on their
`EntityTypeBuilder`. The foreign keys delete the host rows together with the
lineage or revision:

```csharp
modelBuilder.Entity<ArtifactBody>().BelongsToDocumentRevision(body => body.RevisionId);
```

## Reader

`DocumentWorkflowReader<TContext>` reads from any context that maps the tables.
`AddDocumentWorkflowStorage` registers it; a context that only reads uses
`AddDocumentWorkflowReader<TContext>()`. `Load` and `LoadByRevision` return a
validated lineage with its concurrency token. `Lineages` and `Revisions` are
queryable records of the lifecycle and provenance columns, for host queries that
do not need the content. They never expose the payload or the artifact handle.

## Store

`Create` inserts a lineage that holds only its first generated draft. `Save`
writes the lineage when the token still matches. A stale token, concurrent write,
or second replacement of the same revision returns a conflict with the
`ConcurrencyConflict` error code. A write that would remove a revision or change
its provenance, review evidence, artifact or sealed state returns an invalid
result. Dispose the context after a failed save and reload before retrying.

Each write appends the lineage's pending audit entries to the sink before it saves
the context, so the entries commit with the change, and then clears them.
Unreadable payloads and inconsistent stored state return an invalid result.

`PurgeExpiredDrafts` deletes one batch of unfinalized revisions whose retention
expired. It runs in the caller's transaction and asks the
`IDispositionHoldGuard` once for all affected lineages, using the
`DocumentLineageHoldScope` of the host's scope kind; held lineages keep their
revisions and do not use up the batch, so a purge reports zero deletions only
when every expired draft is held. It records a `PurgeDraft` audit entry per deleted revision, advances
the token of lineages that keep revisions, and deletes lineages left empty.
Finalized revisions are never purged.

`DiscardDrafts` deletes the unfinalized revisions the host selected, such as the
drafts of an erasure request, and records a `DiscardDraft` audit entry with the
host's reason code. It leaves finalized and absent revisions alone. The host
checks its disposition holds first.

This package uses EF Core model binding and opts out of NativeAOT compatibility.

## Mediated finalization

Register `AddDocumentFinalizationCommand<TContext, TSource>()` along with
`AddIdempotencyStore<TContext>()` and a host-configured `DocumentFinalizer<TSource>`.
Supply `TimeProvider` to override the system clock. The handler resolves the
idempotency store keyed to the document context, including in hosts with multiple
EF contexts.

In the host's generated mediator module, define an
`ICommand<Result<DocumentFinalizationReceipt>>` that carries a
`DocumentFinalizationRequest`: revision identity, expected lineage version,
approved review revision, operator pseudonym, correlation identifier and
idempotency key. Its handler forwards the request to the injected
`FinalizeDocumentRevisionHandler<TContext, TSource>`. Apply the
[Result transaction behavior](../SharedKernel.Mediator.EntityFrameworkCore/README.md)
to the command. Authorize finalization and supply the operator pseudonym before
sending it, then authorize access to the private artifact handle before delivery.

The transaction covers the lineage, the audit entries and the idempotency entry.
A successful replay returns the original receipt even after a later lifecycle
change. A completed key submitted with different parameters or another operator
returns a conflict. Failed attempts roll back the idempotency claim.

The handler hashes the caller's opaque idempotency key before storing it. Its
idempotency scope is `document-workflow.finalize` and its retention owner is
the lineage GUID in `N` format. Artifact storage happens before the relational
commit; the immutable artifact store contract makes repeated writes of the same
approved output converge on one handle.
