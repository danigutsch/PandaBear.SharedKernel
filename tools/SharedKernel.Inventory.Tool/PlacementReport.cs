using System.Text;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes the results of a placement check as the ordered text report and as JSON.</summary>
internal static class PlacementReport
{
    /// <summary>Renders one line per service, in the order of the results, with the reason beneath each failure. The prefix is MOVE, HOLD, ok or FAIL.</summary>
    /// <param name="results">The results.</param>
    internal static string Text(IReadOnlyList<PlacementResult> results)
    {
        var text = new StringBuilder();
        foreach (var result in results)
        {
            var prefix = result.Ok && result.MoveCandidate ? "MOVE" : result.Ok && result.Held ? "HOLD" : result.Ok ? "ok  " : "FAIL";
            var pending = result.PendingMove is null ? string.Empty : $" pending_move={result.PendingMove}";
            text.Append(prefix).Append(' ').Append(result.Service).Append(": declared=").Append(result.Declared ?? "-").Append(" advised=").Append(result.Advised ?? "-")
                .Append(" gate=").Append(result.Gate ?? "-").Append(pending).Append('\n');
            if (result.Error is not null)
            {
                text.Append("  error=").Append(result.Error).Append('\n');
            }
        }

        return text.ToString().TrimEnd('\n');
    }

    /// <summary>Renders the results as an indented JSON array whose members have their names in ordinal order.</summary>
    /// <param name="results">The results.</param>
    internal static string Json(IReadOnlyList<PlacementResult> results)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartArray();
            foreach (var result in results)
            {
                Member(writer, result);
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Renders the answer for one service as one JSON object.</summary>
    /// <param name="service">The service.</param>
    /// <param name="advice">The answer.</param>
    /// <param name="mode">The mode that produced it.</param>
    internal static string Answer(string service, PlacementAdvice advice, PlacementMode mode)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("service", service);
            writer.WriteString("host", advice.Host);
            writer.WriteString("gate", advice.Gate);
            writer.WriteString("mode", PlacementModes.Name(mode));
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Member(Utf8JsonWriter writer, PlacementResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("advised", result.Advised);
        writer.WriteString("declared", result.Declared);
        if (result.Error is not null)
        {
            writer.WriteString("error", result.Error);
        }

        writer.WriteString("gate", result.Gate);
        if (result.Held)
        {
            writer.WriteBoolean("held", true);
        }

        writer.WriteBoolean("move_candidate", result.MoveCandidate);
        writer.WriteBoolean("ok", result.Ok);
        if (result.PendingMove is not null)
        {
            writer.WriteString("pending_move", result.PendingMove);
        }

        writer.WriteString("service", result.Service);
        writer.WriteEndObject();
    }
}
