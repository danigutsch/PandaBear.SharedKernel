using System.Globalization;

namespace SharedKernel.Repositories;

/// <summary>A temporary repository with verified local SHA-1 history and isolated configuration, refs and working tree.</summary>
public sealed class GitHistorySnapshot : IDisposable
{
    private readonly DirectoryInfo _scratch;

    private GitHistorySnapshot(DirectoryInfo scratch, string directory, string revision, long count, bool fallback) =>
        (_scratch, DirectoryPath, Revision, CommitCount, UsedFullHistoryFallback) = (scratch, directory, revision, count, fallback);

    /// <summary>Gets the temporary working directory for a local consumer of the verified objects.</summary>
    public string DirectoryPath { get; }

    /// <summary>Gets the verified log revision, either a commit ID, a commit range, or <c>--all</c> over the isolated refs.</summary>
    public string Revision { get; }

    /// <summary>Gets the number of commits reachable in the selection.</summary>
    public long CommitCount { get; }

    /// <summary>Gets whether a missing previous push tip caused all fetched branches and tags to be selected.</summary>
    public bool UsedFullHistoryFallback { get; }

    /// <summary>Checks the full local checkout and selects HEAD plus all fetched branches, remote-tracking branches and tags.</summary>
    /// <param name="repository">The complete source repository. Its objects must remain available until disposal.</param>
    /// <param name="gitExecutable">The absolute path of a trusted Git executable.</param>
    /// <param name="cancellationToken">Cancels preparation and discards the temporary repository.</param>
    /// <returns>A snapshot the caller disposes after use.</returns>
    public static async Task<GitHistorySnapshot> OpenAll(string repository, string gitExecutable, CancellationToken cancellationToken) =>
        await Open(repository, gitExecutable, null, null, false, cancellationToken).ConfigureAwait(false);

    /// <summary>Checks that HEAD equals <paramref name="head"/> and selects commits in <paramref name="basis"/>..<paramref name="head"/>.</summary>
    /// <param name="repository">The complete source repository. Its objects must remain available until disposal.</param>
    /// <param name="gitExecutable">The absolute path of a trusted Git executable.</param>
    /// <param name="basis">The complete, lowercase SHA-1 ID of the base commit.</param>
    /// <param name="head">The complete, lowercase SHA-1 ID of the checkout commit.</param>
    /// <param name="cancellationToken">Cancels preparation and discards the temporary repository.</param>
    /// <returns>A snapshot the caller disposes after use.</returns>
    public static async Task<GitHistorySnapshot> OpenRange(string repository, string gitExecutable, string basis, string head, CancellationToken cancellationToken)
    {
        ValidateEvent(basis, head, push: false);
        return await Open(repository, gitExecutable, basis, head, false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Selects the push range, the new head's ancestry for a zero previous ID, or all fetched history when a previous commit is missing.</summary>
    /// <param name="repository">The complete source repository. Its objects must remain available until disposal.</param>
    /// <param name="gitExecutable">The absolute path of a trusted Git executable.</param>
    /// <param name="before">A complete, lowercase SHA-1 ID or forty zeros for a new ref.</param>
    /// <param name="after">The complete, lowercase SHA-1 ID of the checkout commit.</param>
    /// <param name="cancellationToken">Cancels preparation and discards the temporary repository.</param>
    /// <returns>A snapshot the caller disposes after use.</returns>
    public static async Task<GitHistorySnapshot> OpenPush(string repository, string gitExecutable, string before, string after, CancellationToken cancellationToken)
    {
        ValidateEvent(before, after, push: true);
        return await Open(repository, gitExecutable, before, after, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes the temporary repository. The source checkout retains its original refs, config, working tree and objects.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_scratch.FullName))
        {
            _scratch.Delete(recursive: true);
        }
    }

    private static void ValidateEvent(string before, string after, bool push)
    {
        if (!GitHistoryObjects.IsId(before) || !GitHistoryObjects.IsId(after) || after == GitHistoryObjects.Zero || (!push && before == GitHistoryObjects.Zero))
        {
            throw new ArgumentException("Expected full lowercase SHA-1 commit IDs for the requested event.");
        }
    }

    private static async Task<GitHistorySnapshot> Open(string repository, string gitExecutable, string? before, string? after, bool push, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(gitExecutable);
        if (!Path.IsPathFullyQualified(gitExecutable))
        {
            throw new ArgumentException("A trusted absolute Git executable path is required.", nameof(gitExecutable));
        }

        ct.ThrowIfCancellationRequested();
        var scratch = Directory.CreateTempSubdirectory("git-history-");
        try
        {
            var directory = scratch.CreateSubdirectory("scan").FullName;
            var git = new GitHistoryObjects(gitExecutable, scratch.CreateSubdirectory("home").FullName, directory, ct);
            repository = Path.GetFullPath(repository);
            var head = await git.Attach(repository, after).ConfigureAwait(false);
            var (revision, fallback) = await git.Select(head, before, push).ConfigureAwait(false);
            await git.CreateRefs(repository, head, revision == "--all").ConfigureAwait(false);
            await git.Run(directory, ["fsck", "--full", "--no-reflogs", "--no-dangling"], allowDiagnostic: true).ConfigureAwait(false);
            var text = await git.Run(directory, ["rev-list", "--count", revision]).ConfigureAwait(false);
            if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || (revision == "--all" && count == 0))
            {
                throw new InvalidDataException("Git could not enumerate the requested history.");
            }

            return new GitHistorySnapshot(scratch, directory, revision, count, fallback);
        }
        catch
        {
            scratch.Delete(recursive: true);
            throw;
        }
    }
}
