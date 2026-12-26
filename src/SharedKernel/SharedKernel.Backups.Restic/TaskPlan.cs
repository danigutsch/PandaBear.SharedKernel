namespace SharedKernel.Backups.Restic;

/// <summary>Compares the installed files and the registered task with the declaration, and changes them on request.</summary>
/// <param name="definition">The declared task.</param>
/// <param name="store">The task of Task Scheduler.</param>
/// <param name="files">The installed files.</param>
/// <param name="sources">The approved files, each with what returns its checked content. The content is read only when the file is not installed.</param>
internal sealed class TaskPlan(
    TaskDefinition definition, ITaskStore store, IWindowsFiles files, IReadOnlyList<(ApprovedFile File, Func<CancellationToken, Task<byte[]>> Read)> sources)
{
    /// <summary>Reports what differs, or changes it.</summary>
    /// <param name="localTime">The local time.</param>
    /// <param name="apply">Whether to change what differs.</param>
    /// <param name="isElevated">Whether the process has administrator rights.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">A file or the task is not trusted, or an approved file is not the approved one.</exception>
    public async Task<IReadOnlyList<BackupFinding>> Run(DateTime localTime, bool apply, bool isElevated, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(localTime);
        var registered = await store.Read(cancellationToken).ConfigureAwait(false);
        var state = definition.Inspect(registered, today);
        if (state == TaskState.Unknown)
        {
            return [Found(BackupVerdict.Refused, "Another task or another account uses this name. Review that task first.")];
        }

        List<(ApprovedFile File, byte[] Content)> missing = [];
        foreach (var (file, read) in sources)
        {
            if (!await files.IsInstalled(file, cancellationToken).ConfigureAwait(false))
            {
                missing.Add((file, await read(cancellationToken).ConfigureAwait(false)));
            }
        }

        if (state == TaskState.Current && missing.Count == 0)
        {
            return [Found(BackupVerdict.Passed, "The task and its files are as declared.")];
        }

        if (!apply)
        {
            return Pending(state, missing.Select(static entry => entry.File));
        }

        return isElevated
            ? await Apply(registered, state, missing, localTime, cancellationToken).ConfigureAwait(false)
            : [Found(BackupVerdict.Refused, "The change needs an elevated terminal.")];
    }

    private async Task<IReadOnlyList<BackupFinding>> Apply(
        RegisteredTask? registered, TaskState state, List<(ApprovedFile File, byte[] Content)> missing, DateTime localTime, CancellationToken cancellationToken)
    {
        if (await HasChanged(registered, cancellationToken).ConfigureAwait(false))
        {
            return [Changed()];
        }

        foreach (var (file, content) in missing)
        {
            files.Publish(file, content);
            if (!await files.IsInstalled(file, cancellationToken).ConfigureAwait(false))
            {
                return [Found(BackupVerdict.Refused, $"{file.Path} does not have its approved SHA-256 after the installation.")];
            }
        }

        var today = DateOnly.FromDateTime(localTime);
        if (state != TaskState.Current)
        {
            // WHY: The task that was judged must still be the one that the registration replaces.
            if (await HasChanged(registered, cancellationToken).ConfigureAwait(false))
            {
                return [Changed()];
            }

            var firstDay = TimeOnly.FromDateTime(localTime) < definition.Declaration.Start ? today : today.AddDays(1);
            await store.Register(definition.Render(firstDay), update: registered is not null, cancellationToken).ConfigureAwait(false);
        }

        var result = await store.Read(cancellationToken).ConfigureAwait(false);
        return definition.Inspect(result, today) == TaskState.Current
            ? [Found(BackupVerdict.Passed, "The task and its files are now as declared.")]
            : [Found(BackupVerdict.Refused, "Task Scheduler did not keep the declared task.")];
    }

    private List<BackupFinding> Pending(TaskState state, IEnumerable<ApprovedFile> missing)
    {
        List<BackupFinding> findings = [.. missing.Select(file => Found(BackupVerdict.Pending, $"Install {file.Path}."))];
        if (state != TaskState.Current)
        {
            findings.Add(Found(BackupVerdict.Pending, state == TaskState.Missing ? "Register the task." : "Update the task."));
        }

        return findings;
    }

    private async Task<bool> HasChanged(RegisteredTask? registered, CancellationToken cancellationToken) =>
        await store.Read(cancellationToken).ConfigureAwait(false) != registered;

    private BackupFinding Changed() => Found(BackupVerdict.Refused, "The task changed in the meantime. Start again with a new plan.");

    private BackupFinding Found(BackupVerdict verdict, string message) => new(definition.Declaration.Name, verdict, message);
}
