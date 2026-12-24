using System.CommandLine;
using SharedKernel.VictoriaMetrics;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the application's read-only database and alert inspection commands.</summary>
internal static class MetricInspectionCommands
{
    /// <summary>Adds the operator views to the existing metrics command.</summary>
    public static void Add(Command parent, Func<HttpMessageHandler>? transport)
    {
        var expression = new Argument<string>("expr") { Description = "MetricsQL expression." };
        var selector = new Argument<string>("selector") { Description = "Series selector." };
        var label = new Argument<string?>("label") { Arity = ArgumentArity.ZeroOrOne, Description = "Optional label whose values to list." };
        var step = new Option<string?>("--step") { Description = "Explicit instant lookback or range resolution." };
        var start = new Option<string>("--start") { Required = true, Description = "Range start time." };
        var end = new Option<string>("--end") { DefaultValueFactory = _ => "now", Description = "Range end time." };
        var match = new Option<string?>("--match") { Description = "Restrict discovery to this selector." };
        var contains = new Option<string?>("--contains") { Description = "Keep metric names containing this text." };
        var focus = new Option<string?>("--label") { Description = "Break down series counts by this label." };
        var top = new Option<int>("--top") { DefaultValueFactory = _ => 10, Description = "Number of leading series counts." };
        var name = new Option<string?>("--name") { Description = "Keep rules whose name contains this text." };

        MetricInspectionCommand.Add(parent, new Command("archives", "Verify each enabled archive against its own producer's completion and item counts."),
            _ => new("archives"), transport, allowJson: false);
        MetricInspectionCommand.Add(parent, new Command("dashboards", "Check provisioned dashboard targets against their native metrics store."),
            _ => new("dashboards"), transport, allowJson: false);
        MetricInspectionCommand.Add(parent, new Command("query", "Read an instant measurement.") { expression, step },
            p => new("query", MetricQuery.Instant(p.GetRequiredValue(expression), p.GetValue(step)), DefaultWindow: p.GetValue(step) is null, Subject: p.GetRequiredValue(expression)), transport);
        MetricInspectionCommand.Add(parent, new Command("range", "Summarize a range of samples.") { expression, start, end, step },
            p => new("range", MetricQuery.Range(p.GetRequiredValue(expression), p.GetRequiredValue(start), p.GetRequiredValue(end), p.GetValue(step) ?? "1m"), Subject: p.GetRequiredValue(expression)), transport);
        MetricInspectionCommand.Add(parent, new Command("names", "List stored metric names.") { match, contains },
            p => new("names", MetricQuery.LabelValues("__name__", p.GetValue(match)), p.GetValue(contains)), transport);
        MetricInspectionCommand.Add(parent, new Command("labels", "List label names or values.") { label, match },
            p => new("labels", p.GetValue(label) is { } key ? MetricQuery.LabelValues(key, p.GetValue(match)) : MetricQuery.Labels(p.GetValue(match))), transport);
        MetricInspectionCommand.Add(parent, new Command("series", "List matching label sets.") { selector },
            p => new("series", MetricQuery.Series(p.GetRequiredValue(selector)), Subject: p.GetRequiredValue(selector)), transport);
        MetricInspectionCommand.Add(parent, new Command("cardinality", "Read series cardinality from the native TSDB diagnostic.") { top, focus },
            p => new("cardinality", MetricQuery.Cardinality(p.GetValue(top), p.GetValue(focus)), p.GetValue(focus)), transport);
        MetricInspectionCommand.Add(parent, new Command("alerts", "Read remote-written ALERTS and verify the evaluator's liveness.") { step },
            p => new("alerts", MetricQuery.Instant("ALERTS", p.GetValue(step))), transport);
        MetricInspectionCommand.Add(parent, new Command("rules", "List the site's mounted native alert and recording rules.") { name },
            p => new("rules", Filter: p.GetValue(name)), transport);
        AgentUsageCommandLine.Add(parent, transport);
    }
}
