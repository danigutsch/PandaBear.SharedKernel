namespace SharedKernel.Scheduling.Npgsql;

/// <summary>Processes the batches of the jobs that <see cref="PostgreSqlLeasedJobRunner"/> runs. A new scoped instance serves every leased execution.</summary>
public interface ILeasedJobBatch
{
    /// <summary>Processes one batch of the named job.</summary>
    /// <param name="jobName">The name of a job in <see cref="PostgreSqlLeasedJobOptions.Jobs"/>.</param>
    /// <param name="ct">Cancelled when the host stops or the runner lost the lease.</param>
    /// <returns>The number of items processed; the runner repeats the batch until it returns zero.</returns>
    ValueTask<int> Run(string jobName, CancellationToken ct);
}
