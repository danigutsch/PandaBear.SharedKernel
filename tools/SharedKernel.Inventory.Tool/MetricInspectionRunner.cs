using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Obtains independent database and evaluator observations and preserves an unavailable store as unproven.</summary>
internal sealed class MetricInspectionRunner(HttpClient client, TimeSpan timeout, TextWriter output, TextWriter error)
{
    /// <summary>Executes a site inspection with independent per-request deadlines.</summary>
    internal async Task<int> Run(Func<MetricInspection> getView, VictoriaMetricsService service, Uri? origin, string root,
        bool json, CancellationToken token)
    {
        MetricInspection view;
        try
        {
            view = getView();
        }
        catch (ArgumentException)
        {
            return Fail("Supply a valid metric label or native read argument.", "REJECTED");
        }

        try
        {
            if (view.View == "rules")
            {
                var catalog = await Rules(root, service.Rules, token).ConfigureAwait(false);
                if (catalog.IsFailure)
                {
                    return Fail(catalog.ErrorDetails.Detail, "REJECTED");
                }

                MetricAlertOutput.Rules(output, catalog.Value, view.Filter, json);
                return 0;
            }

            if (view.View == "archives")
            {
                return await new ArchiveVerification(output, error).Run(service, root,
                    (expression, window) => origin is null
                        ? Task.FromResult(Result.Error<JsonElement>("Select a VictoriaMetrics service with an operator HTTP endpoint."))
                        : Read(MetricQuery.Instant(expression, window), origin, token), token).ConfigureAwait(false);
            }

            if (origin is null)
            {
                return Fail("Select a VictoriaMetrics service with an operator HTTP endpoint.", "REJECTED");
            }

            if (view.View == "dashboards")
            {
                return await new DashboardVerification(output, error).Run(service, root,
                    (expression, window) => Read(MetricQuery.Instant(expression, window), origin, token), token).ConfigureAwait(false);
            }

            var read = await Read(view.Query!, origin, token).ConfigureAwait(false);
            if (read.IsFailure)
            {
                var subject = view.Subject is null ? view.View : ControlCharacters.Escape(view.Subject);
                return Fail(subject + " — " + read.ErrorDetails.Detail, read.Status == ResultStatus.Unavailable ? "UNPROVEN" : "REJECTED");
            }

            if (view.View == "alerts" && !json)
            {
                return await Alerts(read.Value, service.Rules, root, origin, token).ConfigureAwait(false);
            }

            MetricQueryOutput.Write(output, view, read.Value, json);
            return 0;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidOperationException or JsonException or KeyNotFoundException or IndexOutOfRangeException)
        {
            return Fail("The native result did not have the expected shape.", "UNPROVEN");
        }
    }

    private async Task<int> Alerts(JsonElement data, MetricRuleSource? rules, string root, Uri origin, CancellationToken token)
    {
        if (rules is null)
        {
            return Fail("Declare the evaluator query and its mounted rule directory.", "REJECTED");
        }

        var rows = MetricQueryOutput.Vector(data);
        var health = await Read(MetricQuery.Instant(rules.EvaluatorQuery), origin, token).ConfigureAwait(false);
        MetricAlertOutput.Evaluator(output, health);
        if (rows.GetArrayLength() == 0)
        {
            await output.WriteLineAsync($"(no ALERTS series — nothing firing or pending, if and only if the note above is absent — {origin.AbsoluteUri.TrimEnd('/')})".AsMemory(), token).ConfigureAwait(false);
            return 0;
        }

        var catalog = await Rules(root, rules, token).ConfigureAwait(false);
        if (catalog.IsFailure)
        {
            return Fail(catalog.ErrorDetails.Detail, "REJECTED");
        }

        MetricAlertOutput.Alerts(output, rows, catalog.Value, rules.Directory, origin);
        return 0;
    }

    private static async Task<Result<JsonArray>> Rules(string root, MetricRuleSource? source, CancellationToken token) => source is null
        ? Result.Error<JsonArray>("Declare the mounted rule directory.") : await MetricRuleCatalog.Read(root, source.Directory, token).ConfigureAwait(false);

    private async Task<Result<JsonElement>> Read(MetricQuery query, Uri origin, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        try
        {
            return await query.Read(client, origin, deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Result.Unavailable<JsonElement>("The metrics query timed out.");
        }
    }

    private int Fail(string message, string label)
    {
        error.WriteLine(label + ": " + message);
        return ToolExitCodes.NoResult;
    }
}
