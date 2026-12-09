using System.Globalization;
using System.Text;
using System.Text.Json;

namespace SharedKernel.CI;

/// <summary>
/// Prints and writes the per-file detail of the changed-code coverage that <see cref="CoverageGate"/> counts, so a failed
/// gate names the uncovered lines and conditions.
/// </summary>
internal static class CoverageDetails
{
    /// <summary>Returns the files that count toward the gate, the most uncovered first, then by ordinal path.</summary>
    public static ChangedFileCoverage[] Order(IEnumerable<ChangedFileCoverage> files) =>
        [.. files.Where(static file => file.Total > 0).OrderByDescending(static file => file.Uncovered).ThenBy(static file => file.Path, StringComparer.Ordinal)];

    /// <summary>Writes one summary line per file of <paramref name="files"/>, followed by its uncovered lines and partly covered conditions.</summary>
    public static async Task Print(IReadOnlyList<ChangedFileCoverage> files, TextWriter output, bool wholeRepository = false)
    {
        if (files.Count == 0)
        {
            await output.WriteLineAsync((wholeRepository ? "No repository executable lines or conditions." : "No changed executable lines or conditions.").AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return;
        }

        await output.WriteLineAsync((wholeRepository ? "Uncovered repository code by file, most uncovered first:" : "Uncovered changed code by file, most uncovered first:").AsMemory(), CancellationToken.None).ConfigureAwait(false);
        foreach (var file in files)
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"{file.Path}: {file.Uncovered} uncovered of {file.Total} ({file.HitLines}/{file.Lines} lines, {file.HitConditions}/{file.Conditions} conditions)");
            if (file.UncoveredLines.Length > 0)
            {
                text.Append("\n  uncovered lines: ").AppendJoin(", ", file.UncoveredLines.Select(static line => line.ToString(CultureInfo.InvariantCulture)));
            }

            if (file.PartialConditions.Length > 0)
            {
                text.Append("\n  partial conditions: ").AppendJoin(", ", file.PartialConditions.Select(static condition =>
                    string.Create(CultureInfo.InvariantCulture, $"line {condition.Line} {condition.Covered}/{condition.Total}")));
            }

            foreach (var line in text.ToString().Split('\n'))
            {
                await output.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Writes, as JSON, whether the check counted, the totals and the <paramref name="files"/> it counted, and the
    /// <paramref name="failure"/> of a check that failed. The totals are the sums of the files.
    /// </summary>
    /// <param name="destination">The file to write.</param>
    /// <param name="files">The files that count, or <see langword="null"/> when the check failed before it counted.</param>
    /// <param name="failure">The message of the failure, or <see langword="null"/>.</param>
    public static async Task Write(string destination, IReadOnlyList<ChangedFileCoverage>? files, string? failure)
    {
        var counted = files is not null;
        files ??= [];
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("counted", counted);
            writer.WriteNumber("covered", files.Sum(static file => file.Covered));
            writer.WriteNumber("total", files.Sum(static file => file.Total));
            writer.WriteStartArray("files");
            foreach (var file in files)
            {
                writer.WriteStartObject();
                writer.WriteString("path", file.Path);
                writer.WriteNumber("covered", file.Covered);
                writer.WriteNumber("total", file.Total);
                writer.WriteNumber("uncovered", file.Uncovered);
                writer.WriteNumber("hitLines", file.HitLines);
                writer.WriteNumber("lines", file.Lines);
                writer.WriteNumber("hitConditions", file.HitConditions);
                writer.WriteNumber("conditions", file.Conditions);
                writer.WriteStartArray("uncoveredLines");
                foreach (var line in file.UncoveredLines)
                {
                    writer.WriteNumberValue(line);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("partialConditions");
                foreach (var condition in file.PartialConditions)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("line", condition.Line);
                    writer.WriteNumber("covered", condition.Covered);
                    writer.WriteNumber("total", condition.Total);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            if (failure is not null)
            {
                writer.WriteString("error", failure);
            }

            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        await File.WriteAllBytesAsync(destination, buffer.ToArray(), CancellationToken.None).ConfigureAwait(false);
    }
}
