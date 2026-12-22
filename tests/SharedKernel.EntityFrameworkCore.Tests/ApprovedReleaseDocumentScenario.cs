using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using static SharedKernel.EntityFrameworkCore.Tests.ReleaseDocumentFinalizationSetup;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// A host with a finalizer and a committed, approved release document that has not been finalized, together with the request
/// that finalizes it.
/// </summary>
internal sealed class ApprovedReleaseDocumentScenario : IAsyncDisposable
{
    private ApprovedReleaseDocumentScenario(
        PostgreSqlDocumentWorkflowScenario workflow, ReleaseDocumentArtifactStore artifacts, PersistedDocumentLineage approved)
    {
        Workflow = workflow;
        Artifacts = artifacts;
        Approved = approved;
    }

    /// <summary>Gets the host that runs operations on the document.</summary>
    public PostgreSqlDocumentWorkflowScenario Workflow { get; }

    /// <summary>Gets the artifact store that the finalizer writes to.</summary>
    public ReleaseDocumentArtifactStore Artifacts { get; }

    /// <summary>Gets the committed approved lineage.</summary>
    public PersistedDocumentLineage Approved { get; }

    /// <summary>Gets the request that finalizes the approved revision at its committed version.</summary>
    public DocumentFinalizationRequest Request => ToRequest(Approved);

    /// <summary>Creates the host and commits the approved document, releasing the database if that fails.</summary>
    public static async ValueTask<ApprovedReleaseDocumentScenario> Create(PostgreSqlFixture fixture, CancellationToken ct)
    {
        var artifacts = new ReleaseDocumentArtifactStore();
        var source = new ReleaseDocumentSource();
        var workflow = await PostgreSqlDocumentWorkflowScenario.Create(fixture, ct, Finalizer(source, artifacts), RecordedAt);
        try
        {
            var approved = await PersistApproved(source, workflow, ct);
            return new ApprovedReleaseDocumentScenario(workflow, artifacts, approved);
        }
        catch
        {
            await workflow.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await Workflow.DisposeAsync();
}
