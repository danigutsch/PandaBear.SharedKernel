using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the files that a generator declaration names: bounded, below the declaration's directory, never through a symbolic link.</summary>
internal static class GeneratorInputs
{
    /// <summary>Reads a YAML file with the in-house reader and resolves its aliases.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="reference">The repository-relative path.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">The file cannot be read, is larger than 1 MiB or is not UTF-8.</exception>
    /// <exception cref="FormatException">The file is not YAML that the reader supports.</exception>
    internal static async Task<YamlValue> Yaml(string directory, string reference, CancellationToken ct)
    {
        var text = await EndpointFiles.ReadText(directory, reference, ct).ConfigureAwait(false);
        return YamlDocument.ResolveAliases(YamlDocument.Read(text));
    }

    /// <summary>Reads a catalog file and returns the list that one top-level field holds.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="FormatException">The file is not YAML that the reader supports, or the field is not a list.</exception>
    internal static async Task<IReadOnlyList<YamlValue>> ListField(string directory, string reference, string field, CancellationToken ct)
    {
        var root = await Yaml(directory, reference, ct).ConfigureAwait(false);
        return GeneratorMapping.List(GeneratorMapping.Find(root, field) ?? throw new FormatException($"The file lacks the list '{field}'."), field);
    }
}
