using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Decides which periodic snapshot tasks truly need changing. A configuration module that reports a change on every run for a non-recursive task leaves
/// a lane permanently dirty and breaks the zero-change replay gate that every other lane is held to, so the comparison happens here and only the tasks
/// that genuinely differ are acted on.
/// </summary>
internal static class SnapshotPlanner
{
    // The desired field names and the live field names differ: the middleware renames the cron fields.
    private static readonly (string Desired, string Live)[] ScheduleFields = [("minute", "minute"), ("hour", "hour"), ("day", "dom"), ("month", "month"), ("weekday", "dow")];

    /// <summary>Plans every desired task against the live ones.</summary>
    /// <param name="payload">An object with the lists <c>desired</c> and <c>live</c>.</param>
    /// <exception cref="FormatException">The payload or a task has a shape that cannot be compared.</exception>
    internal static JsonObject Plan(JsonNode? payload)
    {
        var root = PolicyNodes.Object(payload, "The snapshot input");
        PolicyNodes.Exact(root, "The snapshot input", ["desired", "live"], ["version"]);
        var live = PolicyNodes.Array(PolicyNodes.Get(root, "live"), "live").Select(task => PolicyNodes.Object(task, "A live task")).ToArray();
        var actions = new JsonArray();
        foreach (var task in PolicyNodes.Array(PolicyNodes.Get(root, "desired"), "desired"))
        {
            var desired = PolicyNodes.Object(task, "A desired task");
            actions.Add((JsonNode?)Action(desired, live.FirstOrDefault(candidate => Matches(desired, candidate))));
        }

        return new JsonObject { ["actions"] = actions, ["changes_needed"] = new JsonArray(actions.Where(action => action!["action"]!.GetValue<string>() != "noop").Select(action => action!.DeepClone()).ToArray()) };
    }

    /// <summary>Returns <c>day</c> and <c>days</c> alike, as the upper-case unit that the middleware stores.</summary>
    internal static string NormalizeUnit(JsonNode? value)
    {
        var text = (PolicyNodes.Truthy(value) ? PolicyNodes.ComparableText(value) : string.Empty).Trim().ToUpperInvariant();
        return text.Length > 0 && text[^1] == 'S' ? text[..^1] : text;
    }

    private static JsonObject Action(JsonObject desired, JsonObject? live)
    {
        var result = new JsonObject { ["dataset"] = PolicyNodes.Get(desired, "dataset")?.DeepClone(), ["name_format"] = PolicyNodes.Get(desired, "name_format")?.DeepClone() };
        if (live is null)
        {
            result["action"] = "create";
            result["reason"] = "no live task matches this dataset and naming schema";
            return result;
        }

        var differences = Differences(desired, live);
        result["action"] = differences.Count > 0 ? "update" : "noop";
        result["id"] = PolicyNodes.Get(live, "id")?.DeepClone();
        result["reason"] = differences.Count > 0 ? string.Join(", ", differences) : "live task already matches";
        return result;
    }

    // A task is identified by its dataset together with its naming schema.
    private static bool Matches(JsonObject desired, JsonObject live)
        => JsonNode.DeepEquals(PolicyNodes.Get(desired, "dataset"), PolicyNodes.Get(live, "dataset")) && JsonNode.DeepEquals(PolicyNodes.Get(desired, "name_format"), PolicyNodes.Get(live, "naming_schema"));

    private static List<string> Differences(JsonObject desired, JsonObject live)
    {
        var differences = new List<string>();
        if (PolicyNodes.Truthy(PolicyNodes.Get(desired, "recursive")) != PolicyNodes.Truthy(PolicyNodes.Get(live, "recursive")))
        {
            differences.Add("recursive");
        }

        var lifetime = Whole(Required(desired, "lifetime_value"));
        if (lifetime != (PolicyNodes.Truthy(PolicyNodes.Get(live, "lifetime_value")) ? Whole(PolicyNodes.Get(live, "lifetime_value")) : 0))
        {
            differences.Add("lifetime_value");
        }

        if (NormalizeUnit(Required(desired, "lifetime_unit")) != NormalizeUnit(PolicyNodes.Get(live, "lifetime_unit")))
        {
            differences.Add("lifetime_unit");
        }

        if ((!desired.ContainsKey("enabled") || PolicyNodes.Truthy(PolicyNodes.Get(desired, "enabled"))) != PolicyNodes.Truthy(PolicyNodes.Get(live, "enabled")))
        {
            differences.Add("enabled");
        }

        var schedule = PolicyNodes.Get(live, "schedule") as JsonObject ?? new JsonObject();
        differences.AddRange(ScheduleFields
            .Where(field => desired.ContainsKey(field.Desired) && PolicyNodes.ComparableText(PolicyNodes.Get(desired, field.Desired)) != PolicyNodes.ComparableText(PolicyNodes.Get(schedule, field.Live)))
            .Select(field => $"schedule.{field.Live}"));
        return differences;
    }

    private static JsonNode? Required(JsonObject task, string name)
        => task.ContainsKey(name) ? PolicyNodes.Get(task, name) : throw new FormatException($"A desired task lacks {name}.");

    // A whole number, or text of one. A fraction or a flag is refused: a lifetime that was silently rounded would compare equal to a different one.
    private static long Whole(JsonNode? value) => PolicyNodes.Kind(value) switch
    {
        JsonValueKind.Number when PolicyNodes.Number(value) is var number && Math.Floor(number) == number && Math.Abs(number) < 1e15 => (long)number,
        JsonValueKind.String when long.TryParse(value!.GetValue<string>().Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) => number,
        _ => throw new FormatException("A lifetime value must be a whole number.")
    };
}
