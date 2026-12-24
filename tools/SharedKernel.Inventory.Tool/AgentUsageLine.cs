using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>One model call as a harness recorded it: a JSON object on its own line. Its counts have the meaning of the OpenTelemetry GenAI token counters.</summary>
/// <param name="Series">What the call is counted by.</param>
/// <param name="Counts">The count of each of <see cref="Counters"/>, in that order.</param>
internal sealed partial record AgentUsageLine(AgentUsageSeries Series, long[] Counts)
{
    /// <summary>The field of a line and the counter it adds to. The input count includes cached tokens and the output count includes reasoning tokens.</summary>
    public static readonly IReadOnlyList<(string Field, string Metric, bool Required)> Counters =
    [
        ("input", "gen_ai.client.inference.usage.input_tokens", true),
        ("output", "gen_ai.client.inference.usage.output_tokens", true),
        ("reasoningOutput", "gen_ai.client.inference.usage.reasoning.output_tokens", false),
        ("cacheRead", "gen_ai.client.inference.usage.cache_read.input_tokens", false),
        ("cacheWrite", "gen_ai.client.inference.usage.cache_write.input_tokens", false)
    ];

    private const long LargestExactCount = 9_007_199_254_740_992;

    /// <summary>Reads one line. Fields it does not know are ignored, so a newer harness can say more.</summary>
    /// <param name="utf8">The line without its line end.</param>
    /// <exception cref="FormatException">The line is not a usage record.</exception>
    /// <exception cref="JsonException">The line is not JSON.</exception>
    public static AgentUsageLine Parse(ReadOnlyMemory<byte> utf8)
    {
        using var document = JsonDocument.Parse(utf8);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException();
        }

        var harness = Name(root, "harness", required: true)!;
        return HarnessName().IsMatch(harness)
            ? new(new(harness, Name(root, "provider", required: true)!, Name(root, "model", required: true)!, Name(root, "agent", required: false)), [.. Counters.Select(counter => Count(root, counter.Field, counter.Required))])
            : throw new FormatException();
    }

    private static string? Name(JsonElement root, string field, bool required)
        => root.TryGetProperty(field, out var value)
            ? value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 256 } text ? text : throw new FormatException()
            : required ? throw new FormatException() : null;

    private static long Count(JsonElement root, string field, bool required)
        => root.TryGetProperty(field, out var value)
            ? value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var count) && count is >= 0 and <= LargestExactCount ? count : throw new FormatException()
            : required ? throw new FormatException() : 0;

    [GeneratedRegex(@"\A[a-zA-Z0-9_.-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex HarnessName();
}
