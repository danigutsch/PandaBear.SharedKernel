using System.Formats.Tar;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.ServiceRecovery;

/// <summary>Reads and writes fixed bundle members under an owner-only staging directory.</summary>
internal static class RecoveryBundle
{
    /// <summary>Names the PostgreSQL custom-format database dump.</summary>
    public const string Database = "database.dump";
    /// <summary>Names the archive of the Forgejo repository store.</summary>
    public const string Data = "data.tar";
    /// <summary>Names the archive of the Forgejo configuration and signing material.</summary>
    public const string Config = "config.tar";
    /// <summary>Names the archive metadata and independent readback evidence.</summary>
    public const string Manifest = "manifest.json";
    private static readonly string[] Members = [Database, Data, Config, Manifest];

    /// <summary>Checks the native tar payloads and writes all fixed bundle members.</summary>
    public static async Task Pack(string staging, string archive, CancellationToken ct)
    {
        await CheckFiles(Path.Combine(staging, Data), ct).ConfigureAwait(false);
        await CheckFiles(Path.Combine(staging, Config), ct).ConfigureAwait(false);
        using var target = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new TarWriter(target, leaveOpen: true);
        foreach (var member in Members)
        {
            await writer.WriteEntryAsync(Path.Combine(staging, member), member, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Extracts only the expected regular files and validates both nested file archives.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    public static async Task<JsonObject> Unpack(string archive, string staging, CancellationToken ct)
    {
        using var stream = File.OpenRead(archive);
        using var reader = new TarReader(stream);
        var expected = new HashSet<string>(Members, StringComparer.Ordinal);
        while (await reader.GetNextEntryAsync(cancellationToken: ct).ConfigureAwait(false) is { } entry)
        {
            if (!expected.Remove(entry.Name) || entry.EntryType != TarEntryType.RegularFile || entry.DataStream is null
                || (entry.Name == Manifest && entry.Length > 8192))
            {
                throw new RecoveryException("The recovery bundle contains an unsupported or repeated member.");
            }

            using var output = new FileStream(Path.Combine(staging, entry.Name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await entry.DataStream.CopyToAsync(output, ct).ConfigureAwait(false);
        }

        if (expected.Count != 0)
        {
            throw new RecoveryException("The recovery bundle is incomplete.");
        }

        await CheckFiles(Path.Combine(staging, Data), ct).ConfigureAwait(false);
        await CheckFiles(Path.Combine(staging, Config), ct).ConfigureAwait(false);
        return JsonNode.Parse(await BoundedReader.ReadAllText(Path.Combine(staging, Manifest), BoundedReader.ReportFileLimit, ct).ConfigureAwait(false)) as JsonObject
            ?? throw new RecoveryException("The recovery bundle requires a manifest.");
    }

    private static async Task CheckFiles(string path, CancellationToken ct)
    {
        using var stream = File.OpenRead(path);
        using var reader = new TarReader(stream);
        while (await reader.GetNextEntryAsync(cancellationToken: ct).ConfigureAwait(false) is { } entry)
        {
            var name = entry.Name;
            if (name.StartsWith('/', StringComparison.Ordinal) || name.Split('/').Contains("..", StringComparer.Ordinal)
                || entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.Directory))
            {
                throw new RecoveryException("A repository or configuration archive contains a link, special file or escaping path.");
            }
        }
    }
}
