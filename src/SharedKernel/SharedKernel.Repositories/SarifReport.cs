using System.Globalization;
using System.Text.Json;

namespace SharedKernel.Repositories;

/// <summary>The results of a scanner report in SARIF 2.1.0, the open format that most scanners write.</summary>
/// <param name="Runs">How many runs the report has.</param>
/// <param name="Results">The results of all runs, in the order of the report.</param>
public sealed record SarifReport(int Runs, IReadOnlyList<SarifResult> Results)
{
    /// <summary>The largest report that <see cref="Read"/> takes by default: 20 MiB.</summary>
    public const int DefaultMaxBytes = 20 * 1024 * 1024;

    private const string SupportedVersion = "2.1.0";

    /// <summary>Reads a report from a stream.</summary>
    /// <param name="stream">The report as UTF-8.</param>
    /// <param name="maxBytes">The largest report to take.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not above 0.</exception>
    /// <exception cref="InvalidDataException">The report is larger than <paramref name="maxBytes"/>, or <see cref="Parse(ReadOnlySpan{byte})"/> refuses it.</exception>
    public static async Task<SarifReport> Read(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"The scanner report is larger than {maxBytes} bytes."));
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads a report.</summary>
    /// <param name="utf8">The report as UTF-8.</param>
    /// <returns>The report.</returns>
    /// <exception cref="InvalidDataException">The report is not JSON, has another version than 2.1.0, or misses what is needed to trust that a scan finished. The message says which.</exception>
    public static SarifReport Parse(ReadOnlySpan<byte> utf8)
    {
        var reader = new Utf8JsonReader(utf8);
        JsonDocument? parsed;
        try
        {
            if (!JsonDocument.TryParseValue(ref reader, out parsed))
            {
                throw new InvalidDataException("The scanner report is not JSON.");
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The scanner report is not JSON. {exception.Message}", exception);
        }

        using var document = parsed;
        var root = document.RootElement;
        if (root.ValueKind is not JsonValueKind.Object)
        {
            throw new InvalidDataException("The scanner report is not a JSON object.");
        }

        if (Text(root, "version") is not { } version)
        {
            throw new InvalidDataException("The scanner report has no version.");
        }

        if (version != SupportedVersion)
        {
            throw new InvalidDataException($"The scanner report has the version \"{version}\", and only SARIF {SupportedVersion} is read.");
        }

        if (!root.TryGetProperty("runs", out var runs) || runs.ValueKind is not JsonValueKind.Array)
        {
            throw new InvalidDataException("The scanner report has no list of runs.");
        }

        var results = new List<SarifResult>();
        var count = 0;
        foreach (var run in runs.EnumerateArray())
        {
            count++;
            AddRun(run, count, results);
        }

        return new SarifReport(count, results);
    }

    private static void AddRun(JsonElement run, int number, List<SarifResult> results)
    {
        if (run.ValueKind is not JsonValueKind.Object)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Run {number} is not an object."));
        }

        var tool = Member(run, "tool");
        var driver = Member(tool, "driver");
        if (Text(driver, "name") is not { } name || string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Run {number} does not name its tool."));
        }

        // WHY: the standard leaves the list out when a run produced no results because it did not finish.
        if (!run.TryGetProperty("results", out var list) || list.ValueKind is not JsonValueKind.Array)
        {
            throw new InvalidDataException($"The run of \"{name}\" has no list of results, so the scan did not finish.");
        }

        var index = 0;
        foreach (var result in list.EnumerateArray())
        {
            index++;
            if (result.ValueKind is not JsonValueKind.Object)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Result {index} of \"{name}\" is not an object."));
            }

            var reference = Member(result, "rule");
            var rule = FindRule(tool, driver, result, reference);
            var ruleId = Text(result, "ruleId") ?? Text(reference, "id") ?? Text(rule, "id");
            var place = Member(First(Member(result, "locations")), "physicalLocation");
            results.Add(new SarifResult(name, ruleId, LevelOf(result, rule, index, name), MessageOf(result, rule), FileOf(place), LineOf(place)));
        }
    }

    private static JsonElement FindRule(JsonElement tool, JsonElement driver, JsonElement result, JsonElement reference)
    {
        var component = driver;
        if (Number(Member(reference, "toolComponent"), "index") is { } extension)
        {
            component = At(Member(tool, "extensions"), extension);
        }

        var rules = Member(component, "rules");
        if ((Number(result, "ruleIndex") ?? Number(reference, "index")) is { } position)
        {
            return At(rules, position);
        }

        if ((Text(result, "ruleId") ?? Text(reference, "id")) is { } id && rules.ValueKind is JsonValueKind.Array)
        {
            foreach (var rule in rules.EnumerateArray())
            {
                if (Text(rule, "id") == id)
                {
                    return rule;
                }
            }
        }

        return default;
    }

    // WHY: the standard says that a result that is not a failure has no level; otherwise its own level counts, then the default of its rule, then "warning".
    private static SarifLevel LevelOf(JsonElement result, JsonElement rule, int index, string tool)
    {
        if (result.TryGetProperty("level", out var own))
        {
            return own.ValueKind is JsonValueKind.String
                ? Parse(own.GetString()!, index, tool)
                : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Result {index} of \"{tool}\" has a level that is not text."));
        }

        if (Text(result, "kind") is { } kind && kind != "fail")
        {
            return SarifLevel.None;
        }

        return Text(Member(rule, "defaultConfiguration"), "level") is { } inherited ? Parse(inherited, index, tool) : SarifLevel.Warning;
    }

    private static SarifLevel Parse(string level, int index, string tool) => level switch
    {
        "none" => SarifLevel.None,
        "note" => SarifLevel.Note,
        "warning" => SarifLevel.Warning,
        "error" => SarifLevel.Error,
        _ => throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Result {index} of \"{tool}\" has the level \"{level}\", which SARIF {SupportedVersion} does not have.")),
    };

    private static string MessageOf(JsonElement result, JsonElement rule)
    {
        var message = Member(result, "message");
        if (Text(message, "text") is { } text)
        {
            return text;
        }

        if (Text(message, "id") is not { } id)
        {
            return string.Empty;
        }

        if (Text(Member(Member(rule, "messageStrings"), id), "text") is not { } template)
        {
            return id;
        }

        var arguments = Member(message, "arguments");
        if (arguments.ValueKind is JsonValueKind.Array)
        {
            var position = 0;
            foreach (var argument in arguments.EnumerateArray())
            {
                if (argument.ValueKind is JsonValueKind.String)
                {
                    template = template.Replace(string.Create(CultureInfo.InvariantCulture, $"{{{position}}}"), argument.GetString(), StringComparison.Ordinal);
                }

                position++;
            }
        }

        return template;
    }

    private static string? FileOf(JsonElement place) => Text(Member(place, "artifactLocation"), "uri") is { Length: > 0 } uri ? Uri.UnescapeDataString(uri) : null;

    private static int? LineOf(JsonElement place) => Number(Member(place, "region"), "startLine") is > 0 and var line ? line : null;

    private static JsonElement Member(JsonElement parent, string name) =>
        parent.ValueKind is JsonValueKind.Object && parent.TryGetProperty(name, out var value) ? value : default;

    private static JsonElement First(JsonElement list) => At(list, 0);

    private static JsonElement At(JsonElement list, int index) =>
        list.ValueKind is JsonValueKind.Array && index >= 0 && index < list.GetArrayLength() ? list[index] : default;

    private static string? Text(JsonElement parent, string name) => Member(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? Number(JsonElement parent, string name) =>
        Member(parent, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;
}
