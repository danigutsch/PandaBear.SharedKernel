using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads enabled archive identifiers from the original site-owned declaration.</summary>
public static class MetricArchiveRosterFile
{
    private static readonly UTF8Encoding Encoding = new(false, true);

    /// <summary>Resolves a bounded site-relative YAML file and checks its selected flag or collection.</summary>
    /// <param name="root">Trusted site root for relative input files.</param>
    /// <param name="source">The producer and its participant selection.</param>
    /// <param name="token">Cancels file access.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public static async Task<Result<IReadOnlyList<string>>> Read(string root, ArchiveMetricSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        try
        {
            var path = RepositoryPath.Parse(source.Roster.File).ResolveUnder(root);
            var bytes = await BoundedReader.ReadFile(path, 1024 * 1024, token).ConfigureAwait(false)
                ?? throw new FormatException("Archive roster exceeds the input limit.");
            var offset = bytes.AsSpan().StartsWith(Encoding.Preamble) ? Encoding.Preamble.Length : 0;
            var document = YamlDocumentReader.Read(Encoding.GetString(bytes, offset, bytes.Length - offset), allowNullValues: true);
            var fields = document as JsonObject ?? throw new FormatException("Expected an archive roster mapping.");
            if (!fields.TryGetPropertyValue(source.Roster.Field, out var selected) && source.Roster.Label is null)
            {
                return Result.Ok<IReadOnlyList<string>>([]);
            }

            return Result.Ok<IReadOnlyList<string>>(Select(selected, source));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or FormatException)
        {
            return Result.Error<IReadOnlyList<string>>("The declared archive roster could not be read unambiguously.");
        }
    }

    private static string[] Select(JsonNode? field, ArchiveMetricSource source)
    {
        var roster = source.Roster;
        if (roster.Label is null)
        {
            return Enabled(field) ? [source.Name] : [];
        }

        if (field is not JsonArray rows || rows.Count > 1024)
        {
            throw new FormatException("Expected a bounded archive roster.");
        }

        HashSet<string> names = new(StringComparer.Ordinal);
        List<string> selected = [];
        foreach (var row in rows)
        {
            var name = SchemaFields.Text(row?[roster.Member!], "archive identifier");
            if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl) || !names.Add(name))
            {
                throw new FormatException("Expected distinct archive identifiers.");
            }

            if (Enabled(row?[roster.Enabled!]))
            {
                selected.Add(name);
            }
        }

        return [.. selected];
    }

    private static bool Enabled(JsonNode? node) => bool.TryParse(SchemaFields.Text(node, "enabled"), out var active)
        ? active : throw new FormatException("Expected an explicit archive enablement flag.");
}
