using Microsoft.Extensions.Logging;

namespace SharedKernel.Scheduling.Npgsql;

/// <summary>Writes the log messages of the leased job runner under the event IDs that the host supplies.</summary>
/// <remarks>Creates the messages for <paramref name="events"/>.</remarks>
internal sealed class LeasedJobLog(ILogger logger, PostgreSqlLeasedJobLogEvents events)
{
    private readonly ILogger logger = logger;
    private readonly Action<ILogger, string, Exception?> schedulerUnavailable = LoggerMessage.Define<string>(
            LogLevel.Warning, events.SchedulerUnavailable, "Leased job runner could not reach its scheduler. Error type: {ErrorType}.");
    private readonly Action<ILogger, Guid, Exception?> leaseLost = LoggerMessage.Define<Guid>(
            LogLevel.Warning, events.LeaseLost, "Leased job runner no longer owns execution {RunId}.");
    private readonly Action<ILogger, string, Guid, string, Exception?> jobFailed = LoggerMessage.Define<string, Guid, string>(
            LogLevel.Error, events.JobFailed, "Leased job {JobName} failed execution {RunId}. Error type: {ErrorType}.");
    private readonly Action<ILogger, Guid, Exception?> unknownJob = LoggerMessage.Define<Guid>(
            LogLevel.Error, events.UnknownJob, "Leased job runner refused unrecognized execution {RunId}.");

    /// <summary>Logs that the scheduler could not be reached.</summary>
    public void SchedulerUnavailable(string errorType) => schedulerUnavailable(logger, errorType, null);

    /// <summary>Logs that the runner no longer owns an execution.</summary>
    public void LeaseLost(Guid runId) => leaseLost(logger, runId, null);

    /// <summary>Logs that a job failed an execution.</summary>
    public void JobFailed(string jobName, Guid runId, string errorType) => jobFailed(logger, jobName, runId, errorType, null);

    /// <summary>Logs that an execution of an unrecognized job was refused.</summary>
    public void UnknownJob(Guid runId) => unknownJob(logger, runId, null);
}
