using System.Runtime.Versioning;

namespace SharedKernel.Workstation;

/// <summary>
/// Installs files as root as a whole. When a file cannot be installed, or what uses the files refuses them, the previous files come back. A
/// cancellation takes effect between two commands, so the restore does not run beside one.
/// </summary>
/// <param name="files">The files that differ.</param>
/// <param name="programs">The programs of root.</param>
/// <param name="systemRoot">The directory that holds the files of the system.</param>
/// <param name="runtimeDirectory">The private runtime directory of the account.</param>
[SupportedOSPlatform("linux")]
internal sealed class SystemFilesChange(IReadOnlyList<SystemFile> files, SshListenerPrograms programs, string systemRoot, string? runtimeDirectory)
{
    private int _replaced;

    /// <summary>Gets what makes the host use the new files. A failure brings the previous files back.</summary>
    public Func<CancellationToken, Task> Activate { get; init; } = static _ => Task.CompletedTask;

    /// <summary>Gets the commands of root that make the host use the restored files.</summary>
    public IReadOnlyList<string[]> Reactivation { get; init; } = [];

    /// <summary>Gets the file that records the success. It is installed last, and a run without it does the whole change again.</summary>
    public (string Path, ReadOnlyMemory<byte> Content)? Receipt { get; init; }

    /// <summary>Applies the change.</summary>
    /// <exception cref="InvalidOperationException">A part failed. The message says whether the previous files came back.</exception>
    public async Task Apply(CancellationToken cancellationToken)
    {
        var staging = Path.Join(StagingDirectory.Require(runtimeDirectory), $"workstation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging, HomeFileModes.OwnerOnlyDirectory);
        try
        {
            await Stage(staging, cancellationToken).ConfigureAwait(false);
            await InstallOrRestore(staging, cancellationToken).ConfigureAwait(false);
            if (Receipt is { } receipt)
            {
                var source = Path.Join(staging, "receipt");
                await File.WriteAllBytesAsync(source, receipt.Content, CancellationToken.None).ConfigureAwait(false);
                await programs.Copy(source, receipt.Path, SystemFile.Mode, CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    private static string New(string staging, int index) => Path.Join(staging, $"new-{index}");

    private static string Old(string staging, int index) => Path.Join(staging, $"old-{index}");

    private async Task Stage(string staging, CancellationToken cancellationToken)
    {
        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            var current = await InstalledFile.ReadSystem(Path.Join(systemRoot, file.Path), cancellationToken).ConfigureAwait(false);
            if (!InstalledFile.AreSame(current, file.Previous))
            {
                throw new InvalidOperationException($"{file.Path} changed after it was read, and was kept. Run the command again.");
            }

            await File.WriteAllBytesAsync(New(staging, index), file.Content, cancellationToken).ConfigureAwait(false);
            if (file.Previous is { } previous)
            {
                await File.WriteAllBytesAsync(Old(staging, index), previous.Content, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task InstallOrRestore(string staging, CancellationToken cancellationToken)
    {
        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                _replaced = index + 1;
                if (file.KeepsPrevious)
                {
                    await programs.Copy(Old(staging, index), file.Backup, HomeFileModes.OwnerOnly, cancellationToken).ConfigureAwait(false);
                }

                await programs.Copy(New(staging, index), file.Path, SystemFile.Mode, cancellationToken).ConfigureAwait(false);
            }

            await Activate(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception) || exception is OperationCanceledException)
        {
            var problem = await Restore(staging).ConfigureAwait(false);
            if (problem is null && exception is OperationCanceledException)
            {
                throw;
            }

            var outcome = problem is null
                ? "The previous files were restored."
                : $"The previous files were NOT restored completely, so check them: {problem}";
            var running = exception is TimeoutException ? " That command may still be running." : string.Empty;
            throw new InvalidOperationException($"{exception.Message.TrimEnd('.')}.{running} {outcome}", exception);
        }
    }

    /// <summary>
    /// Puts the files back. It tries every part, also after one failed, and ignores a cancellation. Its commands get a quarter of the usual time
    /// limit each, and that limit together.
    /// </summary>
    /// <returns>Why a part failed, or <see langword="null"/>.</returns>
    private async Task<string?> Restore(string staging)
    {
        List<string> problems = [];
        using CancellationTokenSource limit = new(programs.Limit);
        var restoring = programs.Within(programs.Limit / 4);
        for (var index = 0; index < _replaced; index++)
        {
            var file = files[index];
            var old = Old(staging, index);
            await Try(async () => await RestoreFile(restoring, file, old, limit.Token).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var command in Reactivation)
        {
            await Try(async () => await restoring.Run(command, limit.Token).ConfigureAwait(false)).ConfigureAwait(false);
        }

        return problems.Count == 0 ? null : string.Join(' ', problems);

        async Task Try(Func<Task> action)
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (Exception exception) when (StepGuard.IsHostFailure(exception) || exception is OperationCanceledException)
            {
                problems.Add(exception is OperationCanceledException ? "The time for the restore ran out." : exception.Message);
            }
        }
    }

    private static async Task RestoreFile(SshListenerPrograms restoring, SystemFile file, string old, CancellationToken cancellationToken)
    {
        if (file.Previous is { } previous)
        {
            await restoring.Copy(old, file.Path, previous.Mode!.Value, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await restoring.Remove(file.Path, cancellationToken).ConfigureAwait(false);
        }

        if (file.KeepsPrevious)
        {
            await restoring.Remove(file.Backup, cancellationToken).ConfigureAwait(false);
        }
    }
}
