namespace SharedKernel.ObjectStorage;

/// <summary>
/// Finds stored objects that no live reference points to and deletes the ones that stayed unreferenced for a grace period.
/// </summary>
/// <remarks>
/// The grace period protects an object that was uploaded but whose reference is not committed yet. The sweeper never
/// changes a reference and treats a store failure of one object as a result, not as an abort, so one stuck object does
/// not hold back the rest. Cancellation and exceptions other than I/O, authorization and invalid-operation failures
/// propagate.
/// </remarks>
public sealed class ObjectOrphanSweeper
{
    private readonly IObjectStore objectStore;
    private readonly TimeProvider timeProvider;

    /// <summary>Initializes a sweeper over one object store.</summary>
    /// <param name="objectStore">The store that lists and deletes objects.</param>
    /// <param name="timeProvider">The clock that measures the age of an orphan.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null" />.</exception>
    public ObjectOrphanSweeper(IObjectStore objectStore, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(objectStore);
        ArgumentNullException.ThrowIfNull(timeProvider);

        this.objectStore = objectStore;
        this.timeProvider = timeProvider;
    }

    /// <summary>
    /// Compares the stored objects below a prefix with the live references and optionally deletes the old orphans.
    /// </summary>
    /// <param name="prefix">The key prefix that scopes the inventory; the empty string covers every object.</param>
    /// <param name="referencedKeys">The live object references for the same scope.</param>
    /// <param name="deleteOrphans">Whether to delete orphans that are older than <paramref name="orphanGracePeriod" />.</param>
    /// <param name="orphanGracePeriod">The minimum time since the last modification before an orphan may be deleted.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The missing keys, the orphans, and the outcome of each deletion.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="prefix" /> or <paramref name="referencedKeys" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="orphanGracePeriod" /> is negative.</exception>
    public async ValueTask<ObjectOrphanSweepResult> Sweep(
        string prefix,
        IEnumerable<string> referencedKeys,
        bool deleteOrphans,
        TimeSpan orphanGracePeriod,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(referencedKeys);
        ArgumentOutOfRangeException.ThrowIfLessThan(orphanGracePeriod, TimeSpan.Zero);

        var storedObjects = await objectStore.ListObjects(prefix, ct).ConfigureAwait(false);
        var report = ObjectInventoryReport.Compare(storedObjects, referencedKeys);
        var deleted = new List<string>();
        var failures = new List<ObjectDeleteFailure>();
        if (deleteOrphans)
        {
            var deleteBefore = timeProvider.GetUtcNow() - orphanGracePeriod;
            foreach (var orphan in report.OrphanObjects.Where(item => item.LastModifiedAt <= deleteBefore))
            {
                try
                {
                    await objectStore.Delete(orphan.ObjectKey, ct).ConfigureAwait(false);
                    deleted.Add(orphan.ObjectKey);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    failures.Add(new ObjectDeleteFailure(orphan.ObjectKey, exception.GetType().Name));
                }
            }
        }

        return new ObjectOrphanSweepResult(
            report.MissingObjectKeys,
            [.. report.OrphanObjects.Select(static item => item.ObjectKey)],
            deleted.AsReadOnly(),
            failures.AsReadOnly());
    }
}
