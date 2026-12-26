using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>
/// The measured test time of each test project, in <c>.config/test-durations.json</c>: an object that maps the
/// repository-relative project to whole seconds.
/// </summary>
public static partial class TestDurations
{
    /// <summary>The file, relative to the repository root.</summary>
    internal const string RelativePath = ".config/test-durations.json";

    /// <summary>Returns the seconds of each measured test project, or none without the file.</summary>
    /// <exception cref="InvalidOperationException">The file is not a JSON object of positive whole numbers.</exception>
    internal static IReadOnlyDictionary<string, int> Read(string root)
    {
        var path = Path.Combine(root, RelativePath);
        if (!File.Exists(path))
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var seconds = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var project in document.RootElement.EnumerateObject())
            {
                seconds[project.Name] = project.Value.GetInt32() is > 0 and var value ? value : throw new FormatException();
            }

            return seconds;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException(RelativePath + " must be a JSON object that maps each test project to a positive whole number of seconds.", exception);
        }
    }

    /// <summary>
    /// Writes the file from every <c>test.log</c> below <paramref name="evidence"/>, the logs that <c>run</c> retains: each
    /// passed test project gets the seconds of its last line, rounded up. A project that no log names keeps its entry while
    /// its file exists. A log below a directory whose name holds the name of a slice with a runner is left out, because the
    /// seconds size the shards of the slice that owns the test project, which runs on another runner.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="evidence">The directory that holds the logs, in any depth.</param>
    /// <param name="output">Receives the number of recorded test projects.</param>
    /// <param name="ct">Cancels the reading and the writing.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No log names a passed test project of the checkout, or the file is malformed.</exception>
    public static async Task Record(string root, string evidence, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(output);
        var recorded = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var log in await RunnerSliceLogs.Without(root, evidence, Directory.EnumerateFiles(evidence, "test.log", SearchOption.AllDirectories), ct).ConfigureAwait(false))
        {
            await foreach (var line in File.ReadLinesAsync(log, ct).ConfigureAwait(false))
            {
                var match = PassedModule().Match(Colors().Replace(line, string.Empty).Replace('\\', '/'));
                if (match.Success && Project(root, match.Groups["directory"].Value, match.Groups["name"].Value) is { } project)
                {
                    recorded[project] = Math.Max(1, (int)Math.Ceiling(Seconds(match.Groups["duration"].Value)));
                }
            }
        }

        if (recorded.Count == 0)
        {
            throw new InvalidOperationException("No test.log below " + evidence + " names a passed test project of this checkout.");
        }

        var seconds = new SortedDictionary<string, int>(recorded, StringComparer.Ordinal);
        foreach (var (project, value) in Read(root))
        {
            if (File.Exists(Path.Combine(root, project)))
            {
                seconds.TryAdd(project, value);
            }
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            foreach (var (project, value) in seconds)
            {
                writer.WriteNumber(project, value);
            }

            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        await File.WriteAllBytesAsync(Path.Combine(root, RelativePath), buffer.ToArray(), ct).ConfigureAwait(false);
        var counts = recorded.Count.ToString(CultureInfo.InvariantCulture) + " of " + seconds.Count.ToString(CultureInfo.InvariantCulture);
        await output.WriteLineAsync(("Recorded " + counts + " test projects in " + RelativePath + ".").AsMemory(), ct).ConfigureAwait(false);
    }

    // WHY: The log holds the path on the machine that ran the tests, so the project is the longest tail of it that exists here.
    private static string? Project(string root, string directory, string name)
    {
        var segments = directory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Contains("..", StringComparer.Ordinal)
            ? null
            : Enumerable.Range(0, segments.Length)
                .Select(skip => string.Join('/', segments.Skip(skip)) + "/" + name + ".csproj")
                .FirstOrDefault(project => File.Exists(Path.Combine(root, project)));
    }

    private static double Seconds(string duration) =>
        DurationPart().Matches(duration).Sum(static part => double.Parse(part.Groups["value"].Value, CultureInfo.InvariantCulture) * part.Groups["unit"].Value switch
        {
            "h" => 3600,
            "m" => 60,
            "s" => 1,
            _ => 0.001,
        });

    [GeneratedRegex(@"(?<directory>\S+)/bin/\S*/(?<name>[^/\s]+)\.dll \([^)]*\) passed\b.*\((?<duration>[^()]*)\)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PassedModule();

    [GeneratedRegex(@"\x1b\[[0-9;]*m", RegexOptions.CultureInvariant)]
    private static partial Regex Colors();

    [GeneratedRegex(@"(?<value>\d+)(?<unit>ms|h|m|s)", RegexOptions.CultureInvariant)]
    private static partial Regex DurationPart();
}
