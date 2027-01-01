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
    /// <param name="ct">Cancels the reads.</param>
    public async Task<IReadOnlyList<PlannedChange?>> Changes(HomeFile file, HomeDescent descent, ReadOnlyMemory<byte> source, CancellationToken ct) =>
        rule.Planner is { } planner
            ? await planner(descent, source, ct).ConfigureAwait(false)
            : [await Change(file, descent, source, ct).ConfigureAwait(false)];

    private async Task<PlannedChange?> Change(HomeFile file, HomeDescent descent, ReadOnlyMemory<byte> source, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows() && file.Kind == HomeFileKinds.Private)
        {
            PrivateWrite write = new(EngineFileAccess.Current(), descent);
            return write.Plan(await write.Observe(ct).ConfigureAwait(false), source);
        }

        var installed = await HomeWrite.Observe(descent, ct).ConfigureAwait(false);
        if (rule.KeepsExisting && installed is not null)
        {
            return null;
        }

        var content = await rule.Kind.Render(new HomeFileContext(descent.Home, file, source, installed?.Content), ct).ConfigureAwait(false);
        return rule.UsesGitLock
            ? await new GitWrite(descent, git!.Recovery) { KeptVersions = git.KeptVersions }.Plan(installed, content, ct).ConfigureAwait(false)
            : new HomeWrite(descent, installed, content, rule.Access, file.Executable).Plan();
    }
}
