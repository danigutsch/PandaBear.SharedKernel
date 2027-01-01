using System.Globalization;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Reads the file that lists the mutants that need no killing.</summary>
internal static class MutationExemptionFile
{
    /// <summary>Returns the exemptions of <paramref name="file"/>, or none when no file is configured.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="file">The repository-relative file, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">The file is missing, or an entry lacks a value.</exception>
    /// <exception cref="JsonException">The file is not JSON.</exception>
    public static IReadOnlyList<MutationExemption> Read(string root, string? file)
    {
        if (file is null)
        {
            return [];
        }

        var path = RepositoryPath.Parse(file).ResolveUnder(root);
        if (!File.Exists(path))
        {
            throw CiConfigurationFile.Invalid("$.mutation.exemptions names " + file + ", which does not exist.");
        }

        using var document = JsonDocument.Parse(BoundedReader.ReadAllBytes(path, BoundedReader.TextFileLimit));
        var exemptions = new List<MutationExemption>();
        foreach (var entry in document.RootElement.GetProperty("exemptions").EnumerateArray())
        {
            var position = file + ": $.exemptions[" + exemptions.Count.ToString(CultureInfo.InvariantCulture) + "]";
            exemptions.Add(new MutationExemption(
                Text(entry, "file", position), Text(entry, "mutator", position), Text(entry, "original", position), Value(entry, "replacement", position), Text(entry, "reason", position)));
        }

        return exemptions;
    }

    private static string Text(JsonElement entry, string name, string position) =>
        Value(entry, name, position) is { } value && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException(position + "." + name + " must not be blank.");

    private static string Value(JsonElement entry, string name, string position) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new InvalidOperationException(position + "." + name + " must be a string.");
}
