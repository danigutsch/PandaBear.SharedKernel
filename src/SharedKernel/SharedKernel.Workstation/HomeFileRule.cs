using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>How the step treats the files of one kind.</summary>
/// <param name="Kind">Makes the content.</param>
/// <param name="Access">Which permissions the target has.</param>
/// <param name="KeepsExisting">Whether a target that exists needs no change, whatever it holds.</param>
/// <param name="UsesGitLock">Whether the target is written under the lock of Git, which other Git commands also write.</param>
internal sealed record HomeFileRule(IHomeFileKind Kind, HomeFileAccess Access, bool KeepsExisting = false, bool UsesGitLock = false)
{
    /// <summary>
    /// Gets what plans the changes from the way to the target and the source, instead of <see cref="Kind"/>, or <see langword="null"/>. A
    /// kind has it when its target alone does not decide which file changes.
    /// </summary>
    public Func<HomeDescent, ReadOnlyMemory<byte>, CancellationToken, Task<IReadOnlyList<PlannedChange?>>>? Planner { get; init; }
}
