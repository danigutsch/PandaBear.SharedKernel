using System.Text.Json;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one metrics store. Each query has its own deadline, and a query that reaches it leaves the store unavailable instead of failing the command.</summary>
/// <param name="client">The client, whose transport follows no redirect.</param>
/// <param name="store">The store's address.</param>
/// <param name="deadline">How long one query and its answer may take.</param>
internal sealed class MetricStoreReader(HttpClient client, Uri store, TimeSpan deadline)
{
    /// <summary>Runs one query.</summary>
    /// <param name="query">The query.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="OperationCanceledException">The caller cancelled.</exception>
    internal async Task<Result<JsonElement>> Read(MetricQuery query, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline);
        try
        {
            return await query.Read(client, store, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Result.Unavailable<JsonElement>("The metrics query timed out.");
        }
    }
}
