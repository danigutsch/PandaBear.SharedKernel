using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders bounded native database results as operator summaries or JSON.</summary>
internal static class MetricQueryOutput
{
    /// <summary>Renders one read-only database result using the selected view and format.</summary>
    /// <exception cref="FormatException">The native result lacks its expected series or count fields.</exception>
    internal static void Write(TextWriter output, MetricInspection view, JsonElement data, bool json)
    {
        var values = view.View is "query" or "range" or "alerts" ? Vector(data) : data;
        if (view.View is "names" or "labels")
        {
            Names(output, values, view.Filter, json);
            return;
        }

        ValidateShape(view.View, values);
        if (json)
        {
            Json(output, values);
            return;
        }

        if (view.View == "cardinality")
        {
            Cardinality(output, values, view.Filter);
            return;
        }

        var rows = values.EnumerateArray();
        foreach (var row in rows)
        {
            switch (view.View)
            {
                case "range":
                    Range(output, row);
                    break;
                case "series":
                    output.WriteLine(Labels(row));
                    break;
                default:
                    output.WriteLine(FormattableString.Invariant($"{row.GetProperty("value")[1].GetString(),16}  {Labels(row.GetProperty("metric"))}"));
                    break;
            }
        }

        if (view.View == "series")
        {
            output.WriteLine(FormattableString.Invariant($"({values.GetArrayLength()} series)"));
        }
        else if (values.GetArrayLength() == 0)
        {
            output.WriteLine("(no series)");
            if (view.DefaultWindow)
            {
                output.WriteLine("  NOTE  empty is not proof of absence: the default instant query sees five minutes. Re-ask with --step 24h for a nightly series.");
            }
        }
    }

    /// <exception cref="FormatException">The store supplied a null label name.</exception>
    private static void Names(TextWriter output, JsonElement values, string? filter, bool json)
    {
        var names = values.EnumerateArray().Select(x => x.GetString() ?? throw new FormatException());
        var selected = names.Where(x => filter is null || x.Contains(filter, StringComparison.Ordinal)).ToArray();
        if (json)
        {
            Json(output, new JsonArray(selected.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()));
            return;
        }

        foreach (var name in selected)
        {
            output.WriteLine(name);
        }

        output.WriteLine(FormattableString.Invariant($"({selected.Length} names)"));
    }

    /// <exception cref="FormatException">The store returned invalid series or count fields.</exception>
    private static void ValidateShape(string view, JsonElement values)
    {
        if (view == "series" && (values.ValueKind != JsonValueKind.Array || values.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object)))
        {
            throw new FormatException("Expected a list of series label sets.");
        }

        if (view == "cardinality" && (values.ValueKind != JsonValueKind.Object || !values.TryGetProperty("totalSeries", out var series)
            || series.ValueKind != JsonValueKind.Number || !values.TryGetProperty("totalLabelValuePairs", out var pairs) || pairs.ValueKind != JsonValueKind.Number))
        {
            throw new FormatException("Expected native TSDB series and label-value counts.");
        }
    }

    /// <summary>Requires the native array of instant or range series.</summary>
    /// <exception cref="FormatException">The store returned a non-array result.</exception>
    internal static JsonElement Vector(JsonElement data)
    {
        var vector = data.GetProperty("result");
        return vector.ValueKind == JsonValueKind.Array ? vector : throw new FormatException();
    }

    /// <summary>Formats ordered series labels and optionally removes alert identity labels.</summary>
    internal static string Labels(JsonElement labels, bool alert = false)
    {
        var name = !alert && labels.TryGetProperty("__name__", out var metric) ? metric.GetString() ?? "" : "";
        var rest = labels.EnumerateObject().Where(x => x.Name != "__name__" && !(alert && x.Name is "alertstate" or "alertname"))
            .OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Name + "=\"" + JsonEncodedText.Encode(x.Value.GetString() ?? "") + "\"");
        var formatted = string.Join(",", rest);
        return formatted.Length == 0 ? (name.Length == 0 ? "{}" : name) : name + "{" + formatted + "}";
    }

    /// <summary>Prints the supplied native JSON value with indentation.</summary>
    internal static void Json(TextWriter output, JsonNode value) => WriteJson(output, writer => value.WriteTo(writer));

    private static void Json(TextWriter output, JsonElement value) => WriteJson(output, writer => value.WriteTo(writer));

    private static void WriteJson(TextWriter output, Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            write(json);
        }

        output.WriteLine(Encoding.UTF8.GetString(stream.GetBuffer(), 0, checked((int)stream.Length)));
    }

    private static void Range(TextWriter output, JsonElement row)
    {
        output.WriteLine(Labels(row.GetProperty("metric")));
        var points = row.GetProperty("values");
        var count = points.GetArrayLength();
        if (count == 0)
        {
            return;
        }

        var minimum = points[0][1].GetString()!;
        var maximum = minimum;
        foreach (var point in points.EnumerateArray())
        {
            var text = point[1].GetString()!;
            var number = Number(text);
            if (number < Number(minimum))
            {
                minimum = text;
            }

            if (number > Number(maximum))
            {
                maximum = text;
            }
        }

        output.WriteLine(FormattableString.Invariant($"  {count} points  first={points[0][1].GetString()}  last={points[count - 1][1].GetString()}  min={minimum}  max={maximum}"));
    }

    /// <summary>Reads Prometheus sample numbers including native infinities.</summary>
    internal static double Number(string value) => value switch
    {
        "+Inf" or "Inf" => double.PositiveInfinity,
        "-Inf" => double.NegativeInfinity,
        _ => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture)
    };

    private static void Cardinality(TextWriter output, JsonElement status, string? focus)
    {
        output.WriteLine(FormattableString.Invariant($"{status.GetProperty("totalSeries").GetInt64(),12}  series"));
        output.WriteLine(FormattableString.Invariant($"{status.GetProperty("totalLabelValuePairs").GetInt64(),12}  label/value pairs"));
        var groups = new[] { ("series by metric name", "seriesCountByMetricName"), ("series by " + focus, "seriesCountByFocusLabelValue"), ("series by label name", "seriesCountByLabelName") };
        foreach (var (title, key) in groups)
        {
            if (status.TryGetProperty(key, out var entries) && entries.GetArrayLength() > 0)
            {
                output.WriteLine();
                output.WriteLine(title + ":");
                foreach (var entry in entries.EnumerateArray())
                {
                    output.WriteLine(FormattableString.Invariant($"{entry.GetProperty("value").GetInt64(),12}  {entry.GetProperty("name").GetString()}"));
                }
            }
        }
    }
}
