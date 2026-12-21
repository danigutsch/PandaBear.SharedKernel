using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Runs the declared steps that move the impersonation switch, without ever showing what the commands print.</summary>
internal sealed class OpenCloudSwitchRunner
{
    private readonly IReadOnlyList<string[]> enable;
    private readonly IReadOnlyList<string[]> disable;
    private readonly string withheld;
    private readonly IProcessRunner runner;

    private OpenCloudSwitchRunner(IReadOnlyList<string[]> enable, IReadOnlyList<string[]> disable, string withheld, IProcessRunner runner)
    {
        this.enable = enable;
        this.disable = disable;
        this.withheld = withheld;
        this.runner = runner;
    }

    /// <summary>Resolves every declared command up front so that a missing executable is found before any request is made.</summary>
    /// <param name="plan">The declared steps.</param>
    /// <param name="withheldVariable">An environment variable that child commands must not inherit, because it holds the operator's credential.</param>
    /// <param name="executables">Finds a command that is not an absolute path.</param>
    /// <param name="runner">Runs one command and waits for it.</param>
    /// <returns>The runner, or <see langword="null"/> when a command cannot be found.</returns>
    public static OpenCloudSwitchRunner? Create(OpenCloudSwitch plan, string withheldVariable, IExecutableResolver executables, IProcessRunner runner)
    {
        var on = Resolve(plan.Enable, executables);
        var off = Resolve(plan.Disable, executables);
        return on is null || off is null ? null : new(on, off, withheldVariable, runner);
    }

    /// <summary>Turns impersonation on and reports whether a failure left the new value stored.</summary>
    public async Task<OpenCloudSwitchResult> Enable(CancellationToken ct)
    {
        for (var index = 0; index < enable.Count; index++)
        {
            if (!await Run(enable[index], ct).ConfigureAwait(false))
            {
                return index == 0 ? OpenCloudSwitchResult.Untouched : OpenCloudSwitchResult.Landed;
            }
        }

        return OpenCloudSwitchResult.Ready;
    }

    /// <summary>Turns impersonation off. It is never cancelled by the caller's token, because the permissive state must not outlive the run.</summary>
    /// <returns><see langword="true"/> when every step succeeded.</returns>
    public async Task<bool> Disable()
    {
        foreach (var step in disable)
        {
            if (!await Run(step, CancellationToken.None).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the declared disable steps as one line each, for the repair message that names how to turn the switch off by hand.</summary>
    public IEnumerable<string> RepairSteps => disable.Select(static step => string.Join(' ', step));

    private static List<string[]>? Resolve(IReadOnlyList<IReadOnlyList<string>> steps, IExecutableResolver executables)
    {
        var resolved = new List<string[]>();
        foreach (var step in steps)
        {
            var executable = Path.IsPathFullyQualified(step[0]) ? step[0] : executables.Find(step[0]);
            if (executable is null)
            {
                return null;
            }

            resolved.Add([executable, .. step.Skip(1)]);
        }

        return resolved;
    }

    private async Task<bool> Run(string[] step, CancellationToken ct)
    {
        var info = new ProcessStartInfo(step[0]) { UseShellExecute = false };
        info.Environment.Remove(withheld);
        foreach (var argument in step.Skip(1))
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            var completed = await runner.Run(info, null, ct).ConfigureAwait(false);
            return completed.ExitCode == 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or IOException or ArgumentException)
        {
            return false;
        }
    }
}
