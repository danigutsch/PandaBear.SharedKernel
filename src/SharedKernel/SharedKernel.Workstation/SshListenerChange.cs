using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Applies a plan of the SSH listener as a whole. The server checks the new settings before a file is installed. When a later part fails or is
/// canceled, the previous files come back, and the units that ran before run again. A cancellation takes effect between two commands once
/// files change, because the account cannot stop a command of root and a restore must not run beside one.
/// </summary>
/// <param name="plan">The plan.</param>
/// <param name="programs">The programs.</param>
/// <param name="systemRoot">The directory that holds the files of the system.</param>
/// <param name="runtimeDirectory">The private runtime directory of the account.</param>
[SupportedOSPlatform("linux")]
internal sealed class SshListenerChange(SshListenerPlan plan, SshListenerPrograms programs, string systemRoot, string? runtimeDirectory)
{
    private const UnixFileMode Readable = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    private int _replaced;
    private bool _hasChangedUnits;

    /// <summary>Returns the runtime directory, which only the account can use, so nobody can exchange a file there before root reads it.</summary>
    /// <exception cref="InvalidOperationException">The directory is not set, or it is not for the account only.</exception>
    /// <exception cref="IOException">The directory cannot be read.</exception>
    public string RequirePrivateDirectory()
    {
        if (runtimeDirectory is null || !Path.IsPathFullyQualified(runtimeDirectory))
        {
            throw new InvalidOperationException("XDG_RUNTIME_DIR must name the private runtime directory of the account, where the files are staged.");
        }

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtimeDirectory));
        using var directory = LinuxHeldDirectory.Open(path);
        var status = directory.ReadStatus();
        if (!status.IsOwnedByCurrentUser || status.Mode != HomeFileModes.OwnerOnlyDirectory)
        {
            throw new InvalidOperationException("XDG_RUNTIME_DIR must belong to the account and have the permissions 0700.");
        }

        // WHY: Include takes a pattern and ignores one without a match, so the check would pass without the new settings.
        return path.Any(static character => char.IsControl(character) || character is '"' or '\\' or '*' or '?' or '[')
            ? throw new InvalidOperationException("XDG_RUNTIME_DIR must not have a character that sshd reads in another way.")
            : path;
    }

    /// <summary>Applies the plan.</summary>
    /// <exception cref="InvalidOperationException">A part failed. The message says whether the previous state came back.</exception>
    public async Task Apply(CancellationToken cancellationToken)
    {
        var staging = Path.Join(RequirePrivateDirectory(), $"workstation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging, HomeFileModes.OwnerOnlyDirectory);
        try
        {
            await Stage(staging, cancellationToken).ConfigureAwait(false);
            if (plan.HasServer)
            {
                await programs.Check(Path.Join(staging, "check"), cancellationToken).ConfigureAwait(false);
            }

            await ChangeOrRestore(staging, cancellationToken).ConfigureAwait(false);
            if (plan.Target == SshListenerTarget.Listening)
            {
                // WHY: Only this file says that sshd accepted the installed files and the socket started with them, so it comes last. Without it the next
                // run starts the socket again.
                await programs.Copy(Path.Join(staging, "accepted"), SshListenerFiles.Accepted, Readable, CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    private static string New(string staging, int index) => Path.Join(staging, $"new-{index}");

    private static string Old(string staging, int index) => Path.Join(staging, $"old-{index}");

    private static async Task Try(List<string> problems, Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            problems.Add(exception.Message);
        }
    }

    /// <summary>Runs a command of root to its end, unless the work was canceled before it.</summary>
    private static async Task Complete(Func<CancellationToken, Task> command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await command(CancellationToken.None).ConfigureAwait(false);
    }

    private async Task Stage(string staging, CancellationToken cancellationToken)
    {
        var settings = Path.Join(staging, "settings");
        await File.WriteAllBytesAsync(settings, plan.Hardening, cancellationToken).ConfigureAwait(false);

        // WHY: The new settings alone can lack what the main ones name, such as the host keys. The first value of a setting counts, so they come
        // first, and as a file of their own, as the main settings include them, so a Match block in them ends with the file.
        await File.WriteAllTextAsync(Path.Join(staging, "check"), $"Include \"{settings}\"\nInclude /etc/ssh/sshd_config\n", cancellationToken).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Join(staging, "accepted"), plan.Accepted, cancellationToken).ConfigureAwait(false);
        for (var index = 0; index < plan.Files.Length; index++)
        {
            var file = plan.Files[index];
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

    private async Task ChangeOrRestore(string staging, CancellationToken cancellationToken)
    {
        try
        {
            await Install(staging, cancellationToken).ConfigureAwait(false);
            await ChangeUnits(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception) || exception is OperationCanceledException)
        {
            var problem = await Restore(staging).ConfigureAwait(false);
            if (problem is null && exception is OperationCanceledException)
            {
                throw;
            }

            var outcome = problem is null
                ? "The previous files and units were restored."
                : $"The previous state was NOT restored completely, so check the SSH server before you close this session: {problem}";
            var running = exception is TimeoutException ? "The command may still be running. " : string.Empty;
            throw new InvalidOperationException($"{exception.Message.TrimEnd('.')}. {running}{outcome}", exception);
        }
    }

    private async Task Install(string staging, CancellationToken cancellationToken)
    {
        for (var index = 0; index < plan.Files.Length; index++)
        {
            var file = plan.Files[index];
            var (old, @new) = (Old(staging, index), New(staging, index));
            _replaced = index + 1;
            if (file.IsForeign)
            {
                await Complete(async token => await programs.Copy(old, file.Backup, HomeFileModes.OwnerOnly, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
            }

            await Complete(async token => await programs.Copy(@new, file.Path, Readable, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ChangeUnits(CancellationToken cancellationToken)
    {
        if (plan.NeedsReload)
        {
            await ChangeUnit(["daemon-reload"], cancellationToken).ConfigureAwait(false);
        }

        if (plan.Target == SshListenerTarget.Listening)
        {
            await Complete(async token => await programs.Check(null, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
            _hasChangedUnits = true;
            await ChangeUnit(["stop", SshListenerPrograms.Service, SshListenerPrograms.Socket], cancellationToken).ConfigureAwait(false);
            await ChangeUnit(["enable", "--now", SshListenerPrograms.Socket], cancellationToken).ConfigureAwait(false);
        }
        else if (plan.Target == SshListenerTarget.Off)
        {
            _hasChangedUnits = true;
            await ChangeUnit(["disable", "--now", SshListenerPrograms.Service, SshListenerPrograms.Socket], cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ChangeUnit(string[] arguments, CancellationToken cancellationToken) =>
        await Complete(async token => await programs.Units(arguments, token).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Puts the files and the units back. It tries every part, also after one failed, and ignores a cancellation, which would leave the host
    /// without its previous files and without a listener.
    /// </summary>
    /// <returns>Why a part failed, or <see langword="null"/>.</returns>
    private async Task<string?> Restore(string staging)
    {
        List<string> problems = [];
        for (var index = 0; index < _replaced; index++)
        {
            var file = index;
            await Try(problems, async () => await RestoreFile(staging, file).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var command in RestoringCommands())
        {
            await Try(problems, async () => await programs.Units(command, CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
        }

        return problems.Count == 0 ? null : string.Join(' ', problems);
    }

    private async Task RestoreFile(string staging, int index)
    {
        var file = plan.Files[index];
        if (file.Previous is { } previous)
        {
            await programs.Copy(Old(staging, index), file.Path, previous.Mode!.Value, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            await programs.Remove(file.Path, CancellationToken.None).ConfigureAwait(false);
        }

        if (file.IsForeign)
        {
            await programs.Remove(file.Backup, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private IEnumerable<string[]> RestoringCommands()
    {
        if (plan.HasServer)
        {
            yield return ["daemon-reload"];
        }

        if (!_hasChangedUnits)
        {
            yield break;
        }

        // WHY: The socket can already listen with the new files when a later part fails.
        yield return ["stop", SshListenerPrograms.Service, SshListenerPrograms.Socket];
        foreach (var (name, state) in plan.Units)
        {
            yield return [state.IsEnabled ? "enable" : "disable", name];
        }

        foreach (var (name, _) in plan.Units.Where(static unit => unit.State.IsActive))
        {
            yield return ["start", name];
        }
    }
}
