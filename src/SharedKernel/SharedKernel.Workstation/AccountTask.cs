using System.Runtime.Versioning;
using System.Security.Principal;
using SharedKernel.Backups.Restic;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>A task of Task Scheduler with the account that it runs as.</summary>
/// <param name="Sid">The security identifier of the account.</param>
/// <param name="UserName">The name of the account with its domain.</param>
/// <param name="Store">The task.</param>
internal sealed record AccountTask(string Sid, string UserName, ITaskStore Store)
{
    /// <summary>Returns a task of the account that runs the process.</summary>
    /// <exception cref="InvalidOperationException">The account has no security identifier.</exception>
    [SupportedOSPlatform("windows")]
    public static AccountTask OfCurrent(string name, IProcessRunner runner)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("The current account has no security identifier.");
        return new AccountTask(sid, identity.Name, new TaskSchedulerStore(name, sid, identity.Name, runner));
    }
}
