using System.Runtime.Versioning;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Writes a Git configuration under the lock of Git, so no Git command can change it at the same time. The newest replaced versions stay in the
/// recovery directory. On Linux an interrupted write is finished by the next one, and a program that ignores the lock loses no change.
/// </summary>
/// <param name="descent">The way to the configuration.</param>
/// <param name="recoveryPrefix">The start of the name of the recovery directory. The name of the configuration follows.</param>
internal sealed class GitWrite(HomeDescent descent, string recoveryPrefix)
{
    private const string Role = "git";

    private readonly string _recovery = $"{recoveryPrefix}-{descent.Name}";

    /// <summary>Gets how many replaced versions stay in the recovery directory.</summary>
    public int KeptVersions { get; init; } = GitDeclaration.DefaultKeptVersions;

    /// <summary>Gets whether to exchange the files through a journal, which only Linux can do.</summary>
    public bool UsesJournal { get; init; } = OperatingSystem.IsLinux();

    /// <summary>Gets what exchanges two names, or returns <see langword="false"/> when the file system cannot.</summary>
    public Func<string, string, bool> Exchange { get; init; } = AtomicExchange.TryExchange;

    /// <summary>Returns the change that the configuration needs, or <see langword="null"/>.</summary>
    /// <param name="observed">The configuration as it was read, or <see langword="null"/>.</param>
    /// <param name="content">The content it should have.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">Git has the lock, or an interrupted write needs a decision of the user.</exception>
    public async Task<PlannedChange?> Plan(InstalledFile? observed, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        using var location = HomeLocation.Find(descent);
        var isInterrupted = location is not null && await IsInterrupted(location, cancellationToken).ConfigureAwait(false);
        if (IsRight(observed, content) && observed?.Leftover is null && !isInterrupted)
        {
            return null;
        }

        if (location is not null && GitLock.IsHeldByOther(location.Path, RecoveryOf(location)))
        {
            throw new InvalidOperationException(GitLock.HeldMessage(descent.Name));
        }

        var verb = observed switch
        {
            _ when isInterrupted => "finish an interrupted change of",
            null => "create",
            _ when IsRight(observed, content) => "remove a leftover name of",
            _ when observed.Content.Span.SequenceEqual(content.Span) => "correct the permissions of",
            _ => "update",
        };
        return StepGuard.Change($"{verb} {descent.Target}", ChangePrivilege.Unprivileged, async stop => await Apply(observed, content, stop).ConfigureAwait(false));
    }

    private static bool IsRight(InstalledFile? file, ReadOnlyMemory<byte> content) =>
        file is not null && file.Content.Span.SequenceEqual(content.Span) && (file.Mode.GetValueOrDefault() & HomeFileModes.WritableByOthers) == 0;

    private string RecoveryOf(HomeLocation location) => Path.Join(Path.GetDirectoryName(location.Path), _recovery);

    private async Task<bool> IsInterrupted(HomeLocation location, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux() || !UsesJournal)
        {
            RequireRecovery(RecoveryOf(location));
            return GitLock.IsAbandoned(RecoveryOf(location));
        }

        using var journal = KeyJournal.Open(location.Directory!, _recovery, Role, create: false, descent.Target.Value);
        return journal is not null
            && (await journal.IsInterrupted(cancellationToken).ConfigureAwait(false) || GitLock.IsAbandoned(journal.RecoveryPath));
    }

    private async Task Apply(InstalledFile? observed, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        using var location = HomeLocation.Create(descent);
        if (OperatingSystem.IsLinux() && UsesJournal)
        {
            await ApplyWithJournal(location, observed, content, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await ApplyByPath(location.Path, RecoveryOf(location), observed, content, cancellationToken).ConfigureAwait(false);
        }
    }

    [SupportedOSPlatform("linux")]
    private async Task ApplyWithJournal(HomeLocation location, InstalledFile? observed, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        using var journal = KeyJournal.Open(location.Directory!, _recovery, Role, create: true, descent.Target.Value)!;
        GitLock.Tidy(location.Path, journal.RecoveryPath);
        using var taken = GitLock.Take(location.Path, journal.RecoveryPath, cancellationToken);
        await journal.Recover(cancellationToken).ConfigureAwait(false);
        var current = await Current(location.Path, observed, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            Create(location.Path, content, cancellationToken);
        }
        else if (!IsRight(current, content))
        {
            await journal.Replace(current, content, Exchange, cancellationToken).ConfigureAwait(false);
        }

        GitArchive.Prune(journal.RecoveryPath, KeptVersions);
    }

    private async Task ApplyByPath(string path, string recovery, InstalledFile? observed, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(recovery);
        }
        else
        {
            Directory.CreateDirectory(recovery, HomeFileModes.OwnerOnlyDirectory);
        }

        RequireRecovery(recovery);
        GitLock.Tidy(path, recovery);
        using var taken = GitLock.Take(path, recovery, cancellationToken);
        var current = await Current(path, observed, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            Create(path, content, cancellationToken);
        }
        else if (!IsRight(current, content))
        {
            SecureFile.WriteAllBytes(Path.Join(recovery, $"previous.{Guid.CreateVersion7():N}"), current.Content.Span, overwrite: false, cancellationToken);
            SecureFile.WriteAllBytes(path, content.Span, overwrite: true, cancellationToken);
        }

        GitArchive.Prune(recovery, KeptVersions);
    }

    /// <summary>Reads the configuration again, which must still be the observed one.</summary>
    private async Task<InstalledFile?> Current(string path, InstalledFile? observed, CancellationToken cancellationToken)
    {
        var current = await InstalledFile.ReadAndTidy(path, cancellationToken).ConfigureAwait(false);
        return InstalledFile.AreSame(current, observed) ? current : throw Changed();
    }

    private void Create(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (!SecureFile.TryCreate(path, content.Span, cancellationToken))
        {
            throw Changed();
        }
    }

    private void RequireRecovery(string path)
    {
        DirectoryInfo directory = new(path);
        if (directory.LinkTarget is not null
            || File.Exists(path)
            || (!OperatingSystem.IsWindows() && directory.Exists && UnixFileStatus.ReadPath(path) is not { IsOwnedByCurrentUser: true, Mode: HomeFileModes.OwnerOnlyDirectory }))
        {
            throw new InvalidOperationException($"{_recovery} beside {descent.Target} must be a directory that belongs to the account and has the permissions 0700.");
        }
    }

    private InvalidOperationException Changed() => new($"{descent.Target} changed after it was read, and was kept. Run the command again.");
}
