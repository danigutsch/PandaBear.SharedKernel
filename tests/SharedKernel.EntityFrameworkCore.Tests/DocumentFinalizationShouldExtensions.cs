using SharedKernel.DocumentWorkflow;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Named expectations on the outcome of a document finalization.</summary>
internal static class DocumentFinalizationShouldExtensions
{
    /// <summary>Asserts that the audit trail records exactly one finalization.</summary>
    public static void ShouldRecordOneFinalization(this IEnumerable<DocumentLifecycleAuditEntry> audit) =>
        audit.Count(entry => entry.Operation == DocumentLifecycleOperation.Finalize).ShouldBe(1);

    /// <summary>Asserts that the audit trail records no finalization.</summary>
    public static void ShouldRecordNoFinalization(this IEnumerable<DocumentLifecycleAuditEntry> audit) =>
        audit.ShouldNotContain(entry => entry.Operation == DocumentLifecycleOperation.Finalize);

    /// <summary>Asserts that the loaded document is still approved and at the given committed version.</summary>
    public static void ShouldStillBeApprovedAt(this Result<PersistedDocumentLineage> loaded, long version)
    {
        var persisted = loaded.ShouldBeSuccess();
        persisted.Lineage.Revisions[0].Status.ShouldBe(DocumentLifecycleStatus.Approved);
        persisted.Version.ShouldBe(version);
    }
}
