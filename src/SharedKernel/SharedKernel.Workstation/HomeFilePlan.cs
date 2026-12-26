using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Plans the changes of one file of the home directory, and chooses how it is written.</summary>
/// <param name="rule">How the kind of the file is treated.</param>
/// <param name="git">What the kinds of Git share, or <see langword="null"/>.</param>
internal sealed class HomeFilePlan(HomeFileRule rule, GitDeclaration? git)
{
    /// <summary>Returns the changes that a file needs.</summary>
    /// <param name="file">The file.</param>
    /// <param name="descent">The way to its target.</param>
    /// <param name="source">The content of its source.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    public async Task<IReadOnlyList<PlannedChange?>> Changes(HomeFile file, HomeDescent descent, ReadOnlyMemory<byte> source, CancellationToken cancellationToken) =>
        rule.Planner is { } planner
            ? await planner(descent, source, cancellationToken).ConfigureAwait(false)
            : [await Change(file, descent, source, cancellationToken).ConfigureAwait(false)];

    private async Task<PlannedChange?> Change(HomeFile file, HomeDescent descent, ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows() && file.Kind == HomeFileKinds.Private)
        {
            PrivateWrite write = new(EngineFileAccess.Current(), descent);
            return write.Plan(await write.Observe(cancellationToken).ConfigureAwait(false), source);
        }

        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        if (rule.KeepsExisting && installed is not null)
        {
            return null;
        }

        var content = await rule.Kind.Render(new HomeFileContext(descent.Home, file, source, installed?.Content), cancellationToken).ConfigureAwait(false);
        return rule.UsesGitLock
            ? await new GitWrite(descent, git!.Recovery) { KeptVersions = git.KeptVersions }.Plan(installed, content, cancellationToken).ConfigureAwait(false)
            : new HomeWrite(descent, installed, content, rule.Access, file.Executable).Plan();
    }
}
