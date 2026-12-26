namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Creates stores of Task Scheduler.</summary>
internal static class TaskStores
{
    /// <summary>Returns the store of the example task.</summary>
    public static TaskSchedulerStore Create(IProcessRunner runner) => new("Example backup", WindowsTaskScenario.Sid, WindowsTaskScenario.UserName, runner);
}
