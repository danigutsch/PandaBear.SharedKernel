using System.Text.Json;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Asks the metrics store the fixed drill questions, each under its own deadline.</summary>
internal static class DrillStoreReader
{
    /// <summary>Asks every question in order and stops at the first that cannot be answered.</summary>
    /// <param name="transport">The HTTP transport; it is not disposed here.</param>
    /// <param name="origin">The store.</param>
    /// <param name="expressions">The questions.</param>
    /// <param name="window">The lookback.</param>
    /// <param name="deadline">The deadline of each request.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The answers, or what the first failed one said and whether the store was merely unavailable.</returns>
    internal static async Task<(List<JsonElement> Answers, (string Detail, bool Unavailable)? Failure)> Ask(HttpMessageHandler transport, Uri origin, IEnumerable<string> expressions, string window, TimeSpan deadline, CancellationToken ct)
    {
        using var client = new HttpClient(transport, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var store = new MetricStoreReader(client, origin, deadline);
        var answers = new List<JsonElement>();
        foreach (var expression in expressions)
        {
            var read = await store.Read(MetricQuery.Instant(expression, window), ct).ConfigureAwait(false);
            if (read.IsFailure)
            {
                return (answers, (read.ErrorDetails.Detail, read.Status == ResultStatus.Unavailable));
            }

            answers.Add(read.Value);
        }

        return (answers, null);
    }
}
