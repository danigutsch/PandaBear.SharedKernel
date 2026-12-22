using System.Text;

namespace SharedKernel.Repositories;

/// <summary>Compares the files in a directory with commits, through an index of its own.</summary>
/// <param name="git">Runs Git.</param>
/// <param name="directory">The directory.</param>
internal sealed class IsolatedGitFiles(IsolatedGit git, string directory) : IDisposable
{
    // Git ends the mode of a submodule in the index with a space.
    private const string SubmoduleMode = "160000 ";

    private readonly GitWorkTree _files = new(directory, git.NewIndex());

    /// <inheritdoc />
    public void Dispose() => Remove(_files.Index);

    /// <summary>Says which commit the directory has the files of.</summary>
    /// <exception cref="InvalidOperationException">The commit has a submodule.</exception>
    public async Task Load(string commit, CancellationToken ct)
    {
        var files = _files with { Attributes = commit };
        await git.Read("Git could not read the commit", files, ["read-tree", commit], ct).ConfigureAwait(false);
        var entries = await git.Read("Git could not read the commit", files, ["ls-files", "--stage", "-z"], ct).ConfigureAwait(false);
        if (entries.Split('\0').FirstOrDefault(static entry => entry.StartsWith(SubmoduleMode, StringComparison.Ordinal)) is { } submodule)
        {
            throw new InvalidOperationException($"The commit has a submodule, which is not supported: {submodule[(submodule.IndexOf('\t', StringComparison.Ordinal) + 1)..]}");
        }

        // WHY: It fails when files differ, which is fine: it only finds out which ones do not.
        await git.Succeeds(files, ["update-index", "-q", "--refresh"], ct).ConfigureAwait(false);
    }

    /// <summary>Gives the directory the files of a commit or tree.</summary>
    /// <param name="tree">The commit or tree.</param>
    /// <param name="attributes">The commit whose attributes count.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    public async Task Write(string tree, string attributes, CancellationToken ct) =>
        await git.Read("Git could not write the files", _files with { Attributes = attributes }, ["read-tree", "--reset", "-u", tree], ct).ConfigureAwait(false);

    /// <summary>Records the files as a tree, and puts back those that must not change.</summary>
    public async Task<(string Tree, IReadOnlyList<string> PutBack)> Record(string parent, Func<string, bool> canChange, CancellationToken ct)
    {
        List<string> all = [];
        while (true)
        {
            var (tree, putBack) = await RecordOnce(parent, canChange, ct).ConfigureAwait(false);
            all.AddRange(putBack);

            // WHY: Files that a changed ignore file had hidden are visible now.
            if (!putBack.Any(static path => Path.GetFileName(path) == ".gitignore"))
            {
                return (tree, [.. all.Order(StringComparer.Ordinal)]);
            }
        }
    }

    private static void Remove(string index)
    {
        File.Delete(index);

        // WHY: A Git that was stopped leaves it.
        File.Delete(index + ".lock");
    }

    private async Task<(string Tree, IReadOnlyList<string> PutBack)> RecordOnce(string parent, Func<string, bool> canChange, CancellationToken ct)
    {
        await git.Read("Git could not read the files", _files with { Attributes = parent }, ["add", "--all", "--", "."], ct).ConfigureAwait(false);
        var list = await git.Read("Git could not compare the files", _files, ["diff-index", "--cached", "-z", "--raw", "--no-abbrev", "--no-renames", parent], ct).ConfigureAwait(false);
        var fixedChanges = RawChange.Parse(list).Where(change => !canChange(change.Path)).ToArray();
        if (fixedChanges.Length == 0)
        {
            return (await Tree(_files, ct).ConfigureAwait(false), []);
        }

        var allowed = _files with { Index = git.NewIndex() };
        try
        {
            File.Copy(_files.Index, allowed.Index);
            await git.Feed("Git could not put files back", allowed, ["update-index", "-z", "--index-info"], Old(fixedChanges), ct).ConfigureAwait(false);
            var tree = await Tree(allowed, ct).ConfigureAwait(false);
            await Write(tree, parent, ct).ConfigureAwait(false);
            return (tree, [.. fixedChanges.Select(static change => change.Path)]);
        }
        finally
        {
            Remove(allowed.Index);
        }
    }

    private static byte[] Old(IEnumerable<RawChange> changes) => Encoding.UTF8.GetBytes(string.Concat(
        changes.Select(static change => $"{(change.Kind == GitChangeKind.Added ? "0" : change.OldMode)} {change.OldObject}\t{change.Path}\0")));

    private async Task<string> Tree(GitWorkTree files, CancellationToken ct) => await git.Read("Git could not record the files", files, ["write-tree"], ct).ConfigureAwait(false);
}
