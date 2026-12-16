namespace SharedKernel.ObjectStorage;

/// <summary>
/// Reports what an <see cref="ObjectOrphanSweeper" /> found and did.
/// </summary>
/// <param name="MissingObjectKeys">The referenced keys that the store does not hold, in ordinal order.</param>
/// <param name="OrphanObjectKeys">The stored keys without a live reference, in ordinal order, whether or not they were old enough to delete.</param>
/// <param name="DeletedOrphanObjectKeys">The orphans that were deleted.</param>
/// <param name="DeleteFailures">The orphans whose deletion failed with an I/O, authorization or invalid-operation error.</param>
public sealed record ObjectOrphanSweepResult(
    IReadOnlyList<string> MissingObjectKeys,
    IReadOnlyList<string> OrphanObjectKeys,
    IReadOnlyList<string> DeletedOrphanObjectKeys,
    IReadOnlyList<ObjectDeleteFailure> DeleteFailures);
