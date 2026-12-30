using SharedKernel.Backups.Restic;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Registers the scheduled task that starts a WSL distribution together with Windows. A task of the same name that starts another program is
/// never changed.
/// </summary>
/// <param name="declaration">The declaration.</param>
/// <param name="distribution">The name of the distribution, which must be registered for the account.</param>
/// <param name="account">The account that owns the distribution, with the task in Task Scheduler.</param>
/// <param name="runner">Runs <c>wsl.exe</c>.</param>
internal sealed class WslBootStep(WslBootDeclaration declaration, string distribution, AccountTask account, IProcessRunner runner) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => "wsl-boot";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        // WHY: The name becomes part of a command line of the task.
        if (!DeclarationRules.IsName(distribution, "._-"))
        {
            throw new InvalidOperationException("The name of the distribution must have only letters, digits, ., _, and -.");
        }

        var registered = await WslDistributions.Require(runner, distribution, cancellationToken).ConfigureAwait(false);
        WslBootTask task = new(declaration.Task, account.Sid, account.UserName, registered);
        var current = await account.Store.Read(cancellationToken).ConfigureAwait(false);
        return StepGuard.Planned(Description(task, current) is { } description
            ? [StepGuard.Change(description, ChangePrivilege.Elevated, async token => await Register(task, current, token).ConfigureAwait(false))]
            : []);
    }).ConfigureAwait(false);

    /// <summary>Describes the change of the task, or returns <see langword="null"/> when it is the declared one.</summary>
    private static string? Description(WslBootTask task, RegisteredTask? current)
    {
        if (current is null)
        {
            return $"register the scheduled task {task.Name}, which starts {task.Distribution} with Windows";
        }

        string[] differences = [.. task.Differences(current.Xml), .. current.IsProtected ? Array.Empty<string>() : ["access only for administrators and your account"]];
        return differences.Length == 0 ? null : $"replace the scheduled task {task.Name}, with {string.Join(", ", differences)}";
    }

    private async Task Register(WslBootTask task, RegisteredTask? planned, CancellationToken cancellationToken)
    {
        // WHY: The task that was judged must still be the one that the registration replaces.
        if (await account.Store.Read(cancellationToken).ConfigureAwait(false) != planned)
        {
            throw new InvalidOperationException("The task changed in the meantime. Start again with a new plan.");
        }

        await account.Store.Register(task.Render(), update: planned is not null, cancellationToken).ConfigureAwait(false);
        if (Description(task, await account.Store.Read(cancellationToken).ConfigureAwait(false)) is not null)
        {
            throw new InvalidOperationException("Task Scheduler did not keep the declared task.");
        }
    }
}
