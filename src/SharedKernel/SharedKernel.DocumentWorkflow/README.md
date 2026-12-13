# SharedKernel.DocumentWorkflow

Generates structured documents from host-provided source and template ports and
enforces their lifecycle across revisions. A `DocumentLineage` owns every revision
of one document; a `DocumentRevision` carries its provenance, content, review
evidence and, once finalized, its artifact provenance. The lifecycle decisions are
recorded in [the document workflow lifecycle ADR](../../../docs/adr/20261212-document-workflow-lifecycle.md).

The package ID is `PandaBear.SharedKernel.DocumentWorkflow` and the namespace is
`SharedKernel.DocumentWorkflow`.

## Generating content

Implement `IDocumentSource<TSource>` and `IDocumentTemplate<TSource>` around the
application's own models. A template returns `DocumentContent`: a title, language,
captured branding, and ordered `DocumentContentSection`s of classified
`DocumentContentField`s, such as a field section, terms, and terms evidence.
Field identifiers are stable and unique across sections. `ToRenderRequest()`
projects every section in order for `SharedKernel.DocumentRendering`.

`DocumentGenerator<TSource>` generates a lineage with its first draft and
regenerates later revisions. The draft retention it receives sets
`RetentionExpiresAt` on every unfinalized revision.

## Lifecycle

Every operation takes a `DocumentOperationContext` with the actor pseudonym, a
correlation identifier and the time.

- `BeginReview` starts human review of a draft or of a revision returned for changes.
- `EditField` sets a staff override on an editable field. The generated value stays
  in `Value`, the override in `StaffOverride`, and `RenderedValue` returns the override
  when present. A changed value starts a new review revision, so earlier approvals
  no longer apply.
- `Approve` records the approval of the expected lane for the exact review revision
  the reviewer saw, after checking that the source and template are unchanged.
  `DocumentReviewLanes.SingleReviewer` configures one lane, so one authorized person
  can generate, approve and finalize.
- `RequestChanges` returns a revision in review, or an approved revision, for changes.
- `Seal` finalizes the approved revision with the provenance of a stored artifact:
  handle, safe name, length, lowercase SHA-256, media type, renderer version and
  retention policy. Finalizing supersedes every older finalized revision, raises
  `HighestFinalizedRevision`, and clears a regeneration requirement. A revision not
  newer than the finalization history cannot be finalized.
- `Void` withdraws a finalized revision with a host-defined reason code. Only a
  finalized revision can be voided.
- `Regenerate` creates the next revision from any revision that no other revision
  replaced yet, whatever its state. The replaced revision keeps its state, so a
  finalized revision stays current until its successor is finalized. Staff overrides
  carry over to fields with the same identifier when both are editable and the
  generated value is unchanged.
- `RequireRegeneration` marks the lineage when the artifact of a revision cannot be
  reproduced, such as after a restore. That revision and every older one can no
  longer be finalized until a newer revision is. The revision can be one that the
  restored lineage does not hold; then no held revision can be finalized any more.

A host that reads its sources or renders before a decision first asks
`CheckApprovable` or `CheckSealable` whether the state permits it.
`DocumentRevision.CheckOrigin` compares current provenance with the captured one,
for example to warn a reviewer.

Superseded and voided revisions keep their content, review evidence and artifact
provenance. Look revisions up by identity with `GetRevision`.

## Audit entries

Each successful operation appends a `DocumentLifecycleAuditEntry` to
`PendingAuditEntries`: lineage, revision identity and number, operation, actor
pseudonym, correlation identifier, reason code and UTC time, without document
content. The entry implements `IAuditTrailEntry`. The host appends the pending
entries through `IAuditTrailSink<DocumentLifecycleAuditEntry>` in the same unit of
work as the change, then calls `ClearPendingAuditEntries`.

## Finalizing artifacts

`DocumentFinalizer<TSource>` checks the targeted approval and current provenance,
renders the content, rejects empty or oversized output, and supplies the exact
bytes, their lowercase SHA-256 and a safe name to `IDocumentArtifactStore`.
`DocumentFinalizerOptions` sets the media type, file extension, renderer version,
retention policy and size limit. The finalizer rereads provenance after the write
and then seals the revision. A repeated call for a revision already finalized from
the same approval returns it without another write.

Use atomic create-or-read semantics for the artifact identity. A retry of the same
revision, review version, digest and media type returns the same private handle.
An interrupted or stale attempt can leave private, unreferenced content for host
cleanup under its retention and disposition-hold rules.

## Persisting and restoring

`DocumentLineage.Snapshot()` captures the lineage and its revisions;
`DocumentLineage.Restore` validates a stored snapshot before it becomes active.
Restore recomputes each review fingerprint and checks that lifecycle state,
approvals, finalization and retention timestamps, artifact provenance, void
reasons and the finalization history agree. Persist the lineage with an optimistic
concurrency token; the library takes no locks.

The host owns source eligibility, reviewer authorization, transaction boundaries,
artifact bytes and delivery, and retention policy.
