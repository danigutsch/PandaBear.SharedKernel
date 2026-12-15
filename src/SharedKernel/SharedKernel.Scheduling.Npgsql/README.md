# SharedKernel.Scheduling.Npgsql

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

A hosted runner for the durable job leases of `SharedKernel.Npgsql`. `PostgreSqlLeasedJobRunner` registers jobs in the scheduler
tables, then runs a fixed number of slots per host. Each slot acquires a lease, drains the job's batches through
`SharedKernel.Scheduling.BatchDrain`, renews the lease while the batch runs, and completes the execution as `Succeeded` or `Failed`.
PostgreSQL decides which host runs a job, so any number of hosts can run the same runner.

```csharp
services.AddSingleton(new PostgreSqlJobScheduler(dataSource, "scheduling"));
services.AddPostgreSqlLeasedJobs<RetentionBatch>(options =>
{
    options.Jobs["drafts"] = TimeSpan.FromMinutes(10);
    options.Jobs["audit"] = TimeSpan.FromHours(1);
    options.LogEvents = new PostgreSqlLeasedJobLogEvents(
        new EventId(3010), new EventId(3011), new EventId(3012), new EventId(3013));
});

internal sealed class RetentionBatch(RetentionStore store) : ILeasedJobBatch
{
    public ValueTask<int> Run(string jobName, CancellationToken ct) => store.Trim(jobName, ct);
}
```

The schema comes from the host's migrations (`PostgreSqlJobScheduler.CreateSchemaSql`); the runner never creates tables.

## Behaviour

- `Jobs` maps each job name to the fixed delay between the end of an execution and its next due time. All jobs are registered at
  startup and are first due immediately.
- `ILeasedJobBatch` is resolved from a new scope for every leased execution and returns the number of items it processed; the runner
  repeats it until it returns zero.
- A renewal that the database refuses (another host owns the run) logs `LeaseLost` and cancels the batch in progress. The execution
  stays recoverable and another host runs it after the lease expires. Make the batch repeatable for one run id.
- A batch that throws completes the execution as `Failed`; the log carries the exception type, never its message. A lease for a job
  that is not in `Jobs` completes as `TerminalFailure`.
- A transient `NpgsqlException` when acquiring a lease is logged as `SchedulerUnavailable` and the slot waits `IdlePollDelay`; every
  other failure ends the runner and stops the host. Out-of-memory, stack-overflow and thread-abort failures are never reported or
  survived.
- Log event ids come from the host, because event ids are unique per host: `LogEvents` holds the four ids.

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `Jobs` | none (required) | Job name to fixed delay |
| `Slots` | one per job | Executions one host runs at the same time |
| `LeaseDuration` | 2 minutes | Lease length without renewal |
| `RenewalInterval` | 30 seconds | How often a running execution renews; shorter than `LeaseDuration` |
| `IdlePollDelay` | 5 seconds | Wait of an idle or unavailable slot |
| `LogEvents` | none (required) | `SchedulerUnavailable`, `LeaseLost`, `JobFailed`, `UnknownJob` |
