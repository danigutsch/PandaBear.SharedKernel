using SharedKernel.Scheduling.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>The scoped handler that forwards leased job batches to the shared script.</summary>
internal sealed class ScriptedBatchHandler(ScriptedBatch script) : ILeasedJobBatch
{
    /// <inheritdoc />
    public async ValueTask<int> Run(string jobName, CancellationToken ct) => await script.Next(jobName);
}
