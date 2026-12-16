using Microsoft.Extensions.Logging;

namespace SharedKernel.Scheduling.Npgsql;

/// <summary>The event ids of the four messages that <see cref="PostgreSqlLeasedJobRunner"/> logs; the host assigns them from its own block.</summary>
/// <param name="SchedulerUnavailable">A warning: the scheduler tables could not be reached. Properties: <c>ErrorType</c>.</param>
/// <param name="LeaseLost">A warning: the runner no longer owns an execution. Properties: <c>RunId</c>.</param>
/// <param name="JobFailed">An error: a job failed an execution. Properties: <c>JobName</c>, <c>RunId</c>, <c>ErrorType</c>.</param>
/// <param name="UnknownJob">An error: the runner refused an execution of an unregistered job. Properties: <c>RunId</c>.</param>
public sealed record PostgreSqlLeasedJobLogEvents(
    EventId SchedulerUnavailable,
    EventId LeaseLost,
    EventId JobFailed,
    EventId UnknownJob);
