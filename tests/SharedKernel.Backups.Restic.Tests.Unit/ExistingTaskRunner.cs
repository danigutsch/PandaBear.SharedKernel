using System.Diagnostics;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>
/// Runs the real script in Windows PowerShell with a stand-in for Task Scheduler that has a task already. Like Task Scheduler, it keeps the access
/// rules of that task when an update passes others.
/// </summary>
internal sealed class ExistingTaskRunner : IProcessRunner
{
    private const string TaskScheduler = """
        function New-Object {
            $task = [pscustomobject]@{}
            $task | Add-Member ScriptMethod SetSecurityDescriptor { param($rules, $flags) [Console]::Write("$flags $rules") }
            $folder = [pscustomobject]@{ Task = $task }
            $folder | Add-Member ScriptMethod RegisterTask { param($name, $xml, $flags, $account, $password, $logon, $rules) $this.Task }
            $service = [pscustomobject]@{ Folder = $folder }
            $service | Add-Member ScriptMethod Connect { }
            $service | Add-Member ScriptMethod GetFolder { param($path) $this.Folder }
            $service
        }

        """;

    /// <summary>Gets the flags and the access rules that the script set on the task, or an empty string.</summary>
    public string AccessRules { get; private set; } = string.Empty;

    /// <inheritdoc />
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        startInfo.ArgumentList[^1] = TaskScheduler + startInfo.ArgumentList[^1];
        var output = await new BoundedProcessRunner().Run(startInfo, forward, cancellationToken);
        AccessRules = output.StandardOutput;
        return output;
    }
}
