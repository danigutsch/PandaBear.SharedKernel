using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Reads <c>SHA256SUMS</c>, the list of a job image recipe that names each input by its path and its SHA-256.</summary>
internal static partial class ImageInputList
{
    /// <summary>The file name of the list in a recipe.</summary>
    public const string FileName = "SHA256SUMS";

    /// <summary>Returns the hash and the path of one line, <c>&lt;SHA-256&gt;  &lt;relative path&gt;</c>.</summary>
    /// <exception cref="InvalidOperationException">The line has another form, or its path leaves the directory.</exception>
    public static (string Hash, string Path) ParseLine(string line) =>
        line.Split("  ", 2) is [var hash, var path] && Sha256Hex().IsMatch(hash) && RepositoryPath.IsValid(path)
            ? (hash, path)
            : throw new InvalidOperationException($"{FileName} has a line that is not <SHA-256>  <relative path>: {ControlCharacters.Escape(line)}");

    /// <summary>Returns the hash of each input by its path, in ordinal path order.</summary>
    /// <exception cref="InvalidOperationException">The file is missing, a line has another form, or a path is listed twice.</exception>
    public static async Task<SortedDictionary<string, string>> Read(string file, CancellationToken ct)
    {
        if (!File.Exists(file))
        {
            throw new InvalidOperationException($"The checksum list does not exist: {file}.");
        }

        SortedDictionary<string, string> inputs = new(StringComparer.Ordinal);
        foreach (var line in await File.ReadAllLinesAsync(file, ct).ConfigureAwait(false))
        {
            var (hash, path) = ParseLine(line);
            if (!inputs.TryAdd(path, hash))
            {
                throw new InvalidOperationException($"{ControlCharacters.Escape(path)} is listed twice in {FileName}.");
            }
        }

        return inputs;
    }

    /// <summary>Returns <paramref name="files"/> as a count with its noun.</summary>
    public static string Count(int files) => files == 1 ? "1 file" : files.ToString(CultureInfo.InvariantCulture) + " files";

    /// <summary>Matches a lowercase SHA-256.</summary>
    [GeneratedRegex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    public static partial Regex Sha256Hex();
}
