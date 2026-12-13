using System.Text.Json;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Observes the native result of each provisioned Grafana target in the board's own lookback.</summary>
internal sealed class DashboardVerification(TextWriter output, TextWriter error)
{
    private readonly HashSet<(string Board, string Title, string Expression)> _known = [];
    private readonly HashSet<(string Board, string Title, string Expression)> _populated = [];
    private int _checked;
    private int _allowed;
    private int _quiet;
    private bool _failed;

    /// <summary>Reads the provisioned files and checks every resolvable expression against the selected database.</summary>
    internal async Task<int> Run(VictoriaMetricsService service, string root, Func<string, string, Task<Result<JsonElement>>> query, CancellationToken token)
    {
        if (service.Dashboards is not { } source || service.Scrape is not { } scrape)
        {
            Failure("Declare the provisioned dashboard directory and native scrape configuration.");
            return ToolExitCodes.NoResult;
        }

        var catalog = await MetricDashboardFiles.Read(root, source, scrape.Config, token).ConfigureAwait(false);
        if (catalog.IsFailure)
        {
            Failure(catalog.ErrorDetails.Detail);
            return ToolExitCodes.NoResult;
        }

        foreach (var (name, board) in catalog.Value)
        {
            foreach (var target in board.Queries)
            {
                if (!await Check(name, board.Window, target, source, query).ConfigureAwait(false))
                {
                    return ToolExitCodes.NoResult;
                }
            }
        }

        CheckExceptions(source.EmptyUntilPopulated, true);
        CheckExceptions(source.QuietWhenHealthy, false);
        if (_checked == 0)
        {
            Failure(catalog.Value.Count == 0 ? "no dashboard JSON was found" : "no panel expression was queried");
        }

        if (_failed)
        {
            return 1;
        }

        await output.WriteLineAsync(FormattableString.Invariant($"OK {_checked - _allowed - _quiet} of {_checked} panel expressions across {catalog.Value.Count} boards return data; {_allowed} allowlisted as legitimately empty, {_quiet} empty because that is their healthy state").AsMemory(), token).ConfigureAwait(false);
        return 0;
    }

    private async Task<bool> Check(string board, string window, GrafanaMetricQuery target, MetricDashboardSource source,
        Func<string, string, Task<Result<JsonElement>>> query)
    {
        var key = (board, target.Title, target.Expression);
        _known.Add(key);
        var label = board + " / " + target.Title;
        if (target.Unresolved.Count != 0)
        {
            Failure("UNRESOLVED " + string.Join(" ", target.Unresolved) + " in " + label + ": " + target.Expression);
            return true;
        }

        var read = await query(target.Resolved, window).ConfigureAwait(false);
        if (read.IsFailure)
        {
            if (read.Status == ResultStatus.Unavailable)
            {
                await error.WriteLineAsync("UNPROVEN " + ControlCharacters.Escape(label + ": " + read.ErrorDetails.Detail)).ConfigureAwait(false);
                return false;
            }

            Failure(label + ": " + target.Resolved + " -> " + read.ErrorDetails.Detail);
            return true;
        }

        var populated = Populated(read.Value);
        if (!populated.HasValue)
        {
            await error.WriteLineAsync("UNPROVEN " + ControlCharacters.Escape(label) + ": the store returned an invalid instant series.").ConfigureAwait(false);
            return false;
        }

        _checked++;
        if (populated.Value)
        {
            _populated.Add(key);
        }
        else if (source.EmptyUntilPopulated.Any(item => Key(item) == key))
        {
            _allowed++;
        }
        else if (source.QuietWhenHealthy.Any(item => Key(item) == key))
        {
            _quiet++;
        }
        else
        {
            Failure(label + " draws nothing: " + target.Resolved);
        }

        return true;
    }

    private static bool? Populated(JsonElement data)
    {
        var values = MetricQueryOutput.Vector(data);
        var type = data.TryGetProperty("resultType", out var native) ? native.GetString() : "vector";
        return type switch
        {
            "scalar" when IsSample(values) => true,
            "vector" when values.EnumerateArray().All(HasSample) => values.GetArrayLength() > 0,
            _ => null
        };
    }

    private static bool HasSample(JsonElement row) => row.ValueKind == JsonValueKind.Object
        && row.TryGetProperty("metric", out var labels) && labels.ValueKind == JsonValueKind.Object
        && row.TryGetProperty("value", out var sample) && IsSample(sample);

    private static bool IsSample(JsonElement sample) => sample.ValueKind == JsonValueKind.Array && sample.GetArrayLength() == 2
        && sample[0].ValueKind == JsonValueKind.Number && sample[1].ValueKind == JsonValueKind.String;

    private void CheckExceptions(IReadOnlyList<MetricPanelExpectation> entries, bool temporary)
    {
        foreach (var panel in entries)
        {
            var key = Key(panel);
            var reason = !_known.Contains(key) ? "no panel queries this expression"
                : temporary && _populated.Contains(key) ? "now returns data" : null;
            if (reason is not null)
            {
                Failure((temporary ? "STALE-ALLOWLIST " : "STALE-QUIET ") + panel.Board + " / " + panel.Title
                    + ": " + panel.Expression + " " + reason + " (" + panel.Reason + ")");
            }
        }
    }

    private static (string Board, string Title, string Expression) Key(MetricPanelExpectation panel) => (panel.Board, panel.Title, panel.Expression);

    private void Failure(string detail)
    {
        _failed = true;
        error.WriteLine("FAIL " + ControlCharacters.Escape(detail));
    }
}
