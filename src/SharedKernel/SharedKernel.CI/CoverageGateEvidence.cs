using System.Text.Json;

namespace SharedKernel.CI;

/// <summary>The verdict of <c>coverage verify</c> and the inputs it was reached from, written as <c>coverage-gate.json</c>.</summary>
/// <param name="Passed">Whether the covered share reached the threshold.</param>
/// <param name="Threshold">The required percentage.</param>
/// <param name="Covered">The covered changed executable lines and conditions.</param>
/// <param name="Total">The changed executable lines and conditions.</param>
/// <param name="Revision">The checked revision, or <see langword="null"/> when the check failed before reading it.</param>
/// <param name="Parents">The parents of <paramref name="Revision"/>.</param>
/// <param name="BaseRevision">The comparison revision, or <see langword="null"/> to measure the whole repository.</param>
/// <param name="ConfigurationHash">The SHA-256 hash of the CI configuration, or <see langword="null"/> when it was not read.</param>
/// <param name="Files">The coverage reports read.</param>
/// <param name="Incidental">
/// The changed lines that only non-owning test projects hit. It is <see langword="null"/> without <c>coverage.ownership</c>,
/// so the evidence of a repository that does not opt in keeps its properties.
/// </param>
/// <param name="Failure">The message of the failure, or <see langword="null"/> when the check passed.</param>
internal sealed record CoverageGateEvidence(
    bool Passed,
    int Threshold,
    long Covered,
    long Total,
    string? Revision,
    string[] Parents,
    string? BaseRevision,
    string? ConfigurationHash,
    string[] Files,
    (string Path, int[] Lines)[]? Incidental,
    string? Failure)
{
    /// <summary>Writes the evidence to <paramref name="destination"/>, creating its directory, with report paths relative to <paramref name="root"/>.</summary>
    public async Task Write(string destination, string root, IReadOnlyList<ChangedFileCoverage>? measured)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("passed", Passed);
            writer.WriteNumber("thresholdPercent", Threshold);
            writer.WriteNumber("covered", Covered);
            writer.WriteNumber("total", Total);
            writer.WriteString("revision", Revision);
            writer.WriteStartArray("parents");
            foreach (var parent in Parents)
            {
                writer.WriteStringValue(parent);
            }

            writer.WriteEndArray();
            writer.WriteString("base", BaseRevision);
            if (BaseRevision is null)
            {
                writer.WriteString("scope", "wholeRepository");
                if (measured is not null)
                {
                    writer.WriteNumber("hitLines", measured.Sum(static file => file.HitLines));
                    writer.WriteNumber("lines", measured.Sum(static file => file.Lines));
                    writer.WriteNumber("hitConditions", measured.Sum(static file => file.HitConditions));
                    writer.WriteNumber("conditions", measured.Sum(static file => file.Conditions));
                }
            }

            writer.WriteString("configurationSha256", ConfigurationHash);
            writer.WriteStartArray("reports");
            foreach (var file in Files)
            {
                writer.WriteStringValue(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }

            writer.WriteEndArray();
            if (Incidental is not null)
            {
                WriteIncidental(writer, Incidental);
            }

            if (Failure is not null)
            {
                writer.WriteString("error", Failure);
            }

            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        await File.WriteAllBytesAsync(destination, buffer.ToArray(), CancellationToken.None).ConfigureAwait(false);
    }

    private static void WriteIncidental(Utf8JsonWriter writer, (string Path, int[] Lines)[] incidental)
    {
        writer.WriteStartArray("incidentalOnly");
        foreach (var (path, lines) in incidental)
        {
            writer.WriteStartObject();
            writer.WriteString("path", path);
            writer.WriteStartArray("lines");
            foreach (var line in lines)
            {
                writer.WriteNumberValue(line);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
