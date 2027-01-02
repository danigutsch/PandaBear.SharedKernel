using System.Text;
using SharedKernel.Forge;

namespace SharedKernel.Repositories;

/// <summary>
/// Turns a fresh clone into a repository of some of its paths with their history, with <c>git filter-repo</c>, and records
/// where that history came from in <c>provenance/</c>.
/// </summary>
public sealed class RepositoryExtraction
{

    private readonly ExtractionGit _git;

    /// <summary>Creates an extraction that finds <c>git</c> and <c>git-filter-repo</c> on <c>PATH</c>.</summary>
    public RepositoryExtraction() => _git = new ExtractionGit(null);

    /// <summary>Creates an extraction that looks for <c>git-filter-repo</c> in <paramref name="toolDirectory"/> first.</summary>
    internal RepositoryExtraction(string toolDirectory) => _git = new ExtractionGit(toolDirectory);

    /// <summary>Finds what an extraction of <paramref name="paths"/> keeps, and changes nothing.</summary>
    /// <param name="root">The top level of a complete clone without changes.</param>
    /// <param name="paths">The directories, which end in <c>/</c>, and files to keep.</param>
    /// <param name="ct">Cancels Git.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank, or <paramref name="paths"/> is empty.</exception>
    /// <exception cref="InvalidOperationException">The clone is shallow or has changes, a path holds no tracked file or cannot be kept, or Git failed.</exception>
    public async Task<RepositoryExtractionPlan> Plan(string root, IReadOnlyList<string> paths, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentOutOfRangeException.ThrowIfZero(paths.Count, nameof(paths));

        if (await _git.Run(root, ["rev-parse", "--is-shallow-repository"], ct).ConfigureAwait(false) != "false")
        {
            throw new InvalidOperationException("The clone is shallow, so it does not hold the whole history. Clone it again without --depth.");
        }

        var changes = await _git.Run(root, ["status", "--porcelain"], ct).ConfigureAwait(false);
        if (changes.Length > 0)
        {
            throw new InvalidOperationException("The clone has changes. Extract from a fresh clone.");
        }

        var revision = await _git.Run(root, ["rev-parse", "--verify", "HEAD"], ct).ConfigureAwait(false);
        await RefuseOtherBranches(root, ct).ConfigureAwait(false);
        var listed = await _git.Run(root, ["ls-files", "-z", "--full-name"], ct).ConfigureAwait(false);
        var files = listed.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (var path in paths)
        {
            if (!files.Any(file => EarlierFileNames.Holds(path, file)))
            {
                throw new InvalidOperationException($"No tracked file is at {path}.");
            }

        }

        var (earlier, reused) = await EarlierFileNames.Find(_git, root, paths, files, ct).ConfigureAwait(false);
        foreach (var path in paths.Concat(earlier))
        {
            RefuseUnsafe(path);
        }

        return new RepositoryExtractionPlan(revision, [.. paths.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], earlier, reused);
    }

    /// <summary>
    /// Rewrites every branch and tag of the clone so that only the planned paths remain and a commit message names an issue of
    /// the source repository as <c>owner/name#N</c> instead of <c>#N</c>, and writes the record, which the caller commits.
    /// <c>git filter-repo</c> itself refuses a clone that is not fresh.
    /// </summary>
    /// <param name="root">The top level of the clone that <paramref name="plan"/> was made for.</param>
    /// <param name="cluster">The name of the extracted part, for the record.</param>
    /// <param name="sourceRepository">The repository that was cloned, as <c>owner/name</c>.</param>
    /// <param name="plan">What to keep.</param>
    /// <param name="mailmap">
    /// A file in the format of <c>gitmailmap</c> that replaces names and addresses of authors, committers and taggers, or
    /// <see langword="null"/>. Commit messages keep theirs, and the record does not mention the file.
    /// </param>
    /// <param name="ct">Cancels Git.</param>
    /// <returns>The record.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> or <paramref name="cluster"/> is blank, or <paramref name="sourceRepository"/> is not <c>owner/name</c>.</exception>
    /// <exception cref="InvalidOperationException"><c>git filter-repo</c> is missing, refuses the clone, or failed.</exception>
    public async Task<RepositoryProvenance> Run(string root, string cluster, string sourceRepository, RepositoryExtractionPlan plan, string? mailmap, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(cluster);
        ArgumentNullException.ThrowIfNull(plan);
        if (!RepositoryName.TryParse(sourceRepository, out _, out _))
        {
            throw new ArgumentException("The source repository must be owner/name.", nameof(sourceRepository));
        }


        foreach (var path in plan.Paths.Concat(plan.EarlierPaths))
        {
            RefuseUnsafe(path);
        }

        var version = await FilterRepoVersion(root, ct).ConfigureAwait(false);
        var paths = Encoding.UTF8.GetBytes(string.Concat(plan.Paths.Concat(plan.EarlierPaths).Select(static path => FilterLine(path) + "\n")));
        var gitDirectory = Path.GetFullPath(await _git.Run(root, ["rev-parse", "--git-dir"], ct).ConfigureAwait(false), root);
        var inputs = Directory.CreateTempSubdirectory("extraction-");
        try
        {
            var pathsFile = Path.Combine(inputs.FullName, "paths.txt");
            var messagesFile = Path.Combine(inputs.FullName, "messages.txt");
            await File.WriteAllBytesAsync(pathsFile, paths, ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(messagesFile, @"regex:(?<![\w/#&.-])#(\d+)\b==>" + sourceRepository + "#\\1\n", ct).ConfigureAwait(false);
            string[] identities = mailmap is null ? [] : ["--mailmap", Path.GetFullPath(mailmap)];
            await _git.Run(root, ["filter-repo", "--paths-from-file", pathsFile, "--replace-message", messagesFile, .. identities], ct).ConfigureAwait(false);
        }
        finally
        {
            inputs.Delete(recursive: true);
        }

        var filtered = await _git.Run(root, ["rev-parse", "--verify", "HEAD"], ct).ConfigureAwait(false);
        var record = new RepositoryProvenance(cluster, sourceRepository, plan.SourceRevision, filtered, ProvenanceRecord.Hash(paths), version);
        await ProvenanceRecord.Write(root, record, paths, Path.Combine(gitDirectory, "filter-repo", ProvenanceRecord.CommitMapName), ct).ConfigureAwait(false);
        return record;
    }

    /// <summary>Checks the record of an extracted repository against its files and history.</summary>
    /// <param name="root">The top level of the extracted repository.</param>
    /// <param name="ct">Cancels Git.</param>
    /// <returns>Each problem; none when the record holds.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">The repository has no valid record.</exception>
    /// <exception cref="IOException">A file of the record cannot be read.</exception>
    public async Task<IReadOnlyList<string>> Verify(string root, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);

        var (record, problems) = ProvenanceRecord.Check(root);
        var history = await _git.Run(root, ["rev-list", "HEAD"], ct).ConfigureAwait(false);
        if (!history.Split('\n').Contains(record.FilteredRevision, StringComparer.Ordinal))
        {
            problems.Add("The filtered revision is not in the history of HEAD.");
        }

        return problems;
    }

    /// <summary>Refuses a clone with other branches or tags, which the filter would rewrite although nobody looked at their files.</summary>
    private async Task RefuseOtherBranches(string root, CancellationToken ct)
    {
        var branch = await _git.Run(root, ["rev-parse", "--symbolic-full-name", "HEAD"], ct).ConfigureAwait(false);
        var references = await _git.Run(root, ["for-each-ref", "--format=%(refname)"], ct).ConfigureAwait(false);
        var remote = branch.Replace("refs/heads/", "refs/remotes/origin/", StringComparison.Ordinal);
        if (references.Split('\n').FirstOrDefault(reference => reference != branch && reference != remote && reference != "refs/remotes/origin/HEAD") is { } other)
        {
            throw new InvalidOperationException($"The clone holds {other} beside the checked-out branch. Clone it again with --single-branch --no-tags.");
        }
    }

    /// <summary>Returns the line that keeps exactly <paramref name="path"/>; a literal file name would also keep a directory of that name.</summary>
    private static string FilterLine(string path) =>
        path is [.., '/']
            ? "literal:" + path
            : "regex:^" + string.Concat(path.Select(static character => char.IsAscii(character) && !char.IsAsciiLetterOrDigit(character) ? "\\" + character : character.ToString())) + "$";

    /// <summary>Refuses a path that the list of the filter would read as something else, or that the record needs.</summary>
    private static void RefuseUnsafe(string path)
    {
        if (path.AsSpan().ContainsAny('\n', '\r') || path.Contains("==>", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{path} cannot be kept, because git filter-repo reads a line break or ==> in a path as another instruction.");
        }

        if (path == ProvenanceRecord.DirectoryName || EarlierFileNames.Holds(ProvenanceRecord.DirectoryName + "/", path))
        {
            throw new InvalidOperationException($"{path} cannot be kept, because {ProvenanceRecord.DirectoryName}/ receives the record of the extraction.");
        }
    }

    private async Task<string> FilterRepoVersion(string root, CancellationToken ct)
    {
        try
        {
            return await _git.Run(root, ["filter-repo", "--version"], ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException("git filter-repo does not run. Install git-filter-repo, and Python for it, on PATH. " + exception.Message, exception);
        }
    }
}
