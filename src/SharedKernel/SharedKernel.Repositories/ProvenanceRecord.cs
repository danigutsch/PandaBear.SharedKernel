using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Writes and checks the files of an extraction's record.</summary>
internal static class ProvenanceRecord
{
    /// <summary>The directory of the record at the top level of the repository.</summary>
    public const string DirectoryName = "provenance";

    /// <summary>The list that joins each source commit to the commit it became.</summary>
    public const string CommitMapName = "commit-map";

    private const string RecordName = "source.json";
    private const string PathsName = "paths.txt";

    /// <summary>Returns the lowercase hexadecimal SHA-256 hash of a path list.</summary>
    public static string Hash(byte[] paths) => Convert.ToHexStringLower(SHA256.HashData(paths));

    /// <summary>Writes the record into a repository that has none.</summary>
    /// <exception cref="InvalidOperationException">Something is in the place of the record, also a link.</exception>
    public static async Task Write(string root, RepositoryProvenance record, byte[] paths, string commitMap, CancellationToken ct)
    {
        var directory = Path.Combine(root, DirectoryName);
        if (Path.Exists(directory) || new FileInfo(directory).LinkTarget is not null)
        {
            throw new InvalidOperationException($"{DirectoryName} exists in the clone, so the record was not written.");
        }

        Directory.CreateDirectory(directory);
        File.Copy(commitMap, Path.Combine(directory, CommitMapName));
        await File.WriteAllBytesAsync(Path.Combine(directory, PathsName), paths, ct).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(record, RepositoryProvenanceJsonContext.Default.RepositoryProvenance) + "\n";
        await File.WriteAllTextAsync(Path.Combine(directory, RecordName), json, ct).ConfigureAwait(false);
    }

    /// <summary>Reads the record and checks its files against each other.</summary>
    /// <returns>The record and each problem.</returns>
    /// <exception cref="InvalidOperationException">The repository has no valid record.</exception>
    /// <exception cref="IOException">A file of the record cannot be read.</exception>
    public static (RepositoryProvenance Record, List<string> Problems) Check(string root)
    {
        var directory = Path.Combine(root, DirectoryName);
        RepositoryProvenance? record;
        try
        {
            record = JsonSerializer.Deserialize(
                BoundedReader.ReadAllText(Path.Combine(directory, RecordName), BoundedReader.TextFileLimit), RepositoryProvenanceJsonContext.Default.RepositoryProvenance);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"{DirectoryName}/{RecordName} is not a valid record: {exception.Message}", exception);
        }

        if (record is null)
        {
            throw new InvalidOperationException($"{DirectoryName}/{RecordName} is not a valid record.");
        }

        List<string> problems = [];
        var paths = BoundedReader.ReadAllText(Path.Combine(directory, PathsName), BoundedReader.TextFileLimit);
        if (Hash(Encoding.UTF8.GetBytes(paths)) != record.PathsSha256)
        {
            problems.Add($"{DirectoryName}/{PathsName} does not have the recorded SHA-256 hash.");
        }

        var commits = BoundedReader.ReadAllText(Path.Combine(directory, CommitMapName), BoundedReader.TextFileLimit);
        var map = commits.Split('\n')
            .Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(static pair => pair.Length == 2)
            .ToArray();

        // WHY: The filter drops a commit that changes no kept path and maps it to zeros; the filtered revision is then the
        // nearest kept one before it.
        var target = Array.Find(map, pair => pair[0] == record.SourceRevision)?[1];
        if (target is null || (target != record.FilteredRevision && target.Trim('0').Length > 0) || !Array.Exists(map, pair => pair[1] == record.FilteredRevision))
        {
            problems.Add($"{DirectoryName}/{CommitMapName} does not map the source revision to the filtered revision.");
        }

        return (record, problems);
    }
}
