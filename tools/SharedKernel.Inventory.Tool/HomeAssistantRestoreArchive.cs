using System.Formats.Tar;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>The identity of a supervisor backup, read from the archive itself rather than from anything an endpoint echoes back.</summary>
/// <param name="Path">The archive file.</param>
/// <param name="Slug">The backup's identifier.</param>
/// <param name="Date">The date the archive records, or null when it records none.</param>
internal sealed partial record HomeAssistantRestoreArchive(string Path, string Slug, string? Date)
{
    private const string MetadataMember = "backup.json";
    private const string CoreMemberPrefix = "homeassistant";

    /// <summary>Finds the archive that would actually be restored: the most recent one. An empty tree is the shape of a restore that silently did not happen, not of a site with no backups.</summary>
    /// <exception cref="InvalidDataException">No archive is there.</exception>
    internal static string Newest(string root)
    {
        var archives = Directory.EnumerateFiles(root, "*.tar", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseSensitive })
            .Where(static path => path.EndsWith(".tar", StringComparison.Ordinal)).OrderBy(File.GetLastWriteTimeUtc).ThenBy(static path => path, StringComparer.Ordinal).ToArray();
        return archives.Length > 0 ? archives[^1] : throw new InvalidDataException("No .tar came out of the repository; a restore that matches no snapshot exits successfully having written nothing, and this is what it looks like.");
    }

    /// <summary>Reads what the supervisor's metadata says and checks that the payload is there.</summary>
    /// <exception cref="InvalidDataException">The file is not a supervisor backup, carries metadata without the payload or names no usable slug.</exception>
    /// <exception cref="System.Text.Json.JsonException">The metadata is not JSON.</exception>
    internal static async Task<HomeAssistantRestoreArchive> Read(string path, CancellationToken ct)
    {
        var stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.Asynchronous });
        await using (stream.ConfigureAwait(false))
        {
            using var reader = new TarReader(stream);
            byte[]? metadata = null;
            var payload = false;
            while (await reader.GetNextEntryAsync(false, ct).ConfigureAwait(false) is { } entry)
            {
                var name = entry.Name.TrimStart('.', '/');
                if (name == MetadataMember && metadata is null)
                {
                    metadata = entry.DataStream is null ? [] : await BoundedReader.ReadToEnd(entry.DataStream, 1_048_576, ct).ConfigureAwait(false) ?? throw new InvalidDataException("The archive metadata exceeds the input limit.");
                }
                else if (name.StartsWith(CoreMemberPrefix, StringComparison.Ordinal))
                {
                    payload = true;
                }
            }

            return metadata is null ? throw new InvalidDataException("The archive has no backup.json: the bytes came back, but they are not a supervisor backup.")
                : !payload ? throw new InvalidDataException("backup.json is there and the homeassistant payload is not: metadata describing a backup that is not in the file restores nothing.")
                : From(path, metadata);
        }
    }

    private static HomeAssistantRestoreArchive From(string path, byte[] metadata)
    {
        var facts = JsonNode.Parse(metadata.Length == 0 ? "{}"u8 : metadata) as JsonObject ?? throw new InvalidDataException("backup.json is not an object.");
        var slug = (facts["slug"] as JsonValue)?.TryGetValue<string>(out var text) == true ? text : null;
        var date = (facts["date"] as JsonValue)?.TryGetValue<string>(out var recorded) == true && recorded.Length <= 64 && !recorded.Any(char.IsControl) ? recorded : null;
        return slug is not null && Identifier().IsMatch(slug) ? new(path, slug, date) : throw new InvalidDataException("backup.json names no usable slug.");
    }

    /// <summary>Tells whether the text can be a backup identifier, which is also what keeps it safe to print and to send.</summary>
    internal static bool IsIdentifier(string text) => Identifier().IsMatch(text);

    [GeneratedRegex(@"\A[A-Za-z0-9_\-]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
