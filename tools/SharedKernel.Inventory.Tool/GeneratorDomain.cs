using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where a site's public domain is read from, so that it stays in the one file that already decides it.</summary>
/// <param name="File">The repository-relative YAML file.</param>
/// <param name="Key">The top-level field that holds the domain.</param>
internal sealed record GeneratorDomain(string File, string Key)
{
    /// <summary>Reads the <c>domain</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete or names an invalid path or key.</exception>
    internal static GeneratorDomain Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "domain", ["file", "key"], []);
        return new(GeneratorValues.Path(fields["file"], "domain.file"), GeneratorValues.Identifier(fields["key"], "domain.key"));
    }

    /// <summary>Reads the domain from its file.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="FormatException">The field is missing or does not hold a DNS name.</exception>
    internal async Task<string> Resolve(string directory, CancellationToken ct)
    {
        var root = await GeneratorInputs.Yaml(directory, File, ct).ConfigureAwait(false);
        var value = GeneratorMapping.Find(root, Key) ?? throw new FormatException("The domain file lacks the declared key.");
        return GeneratorValues.Domain(GeneratorValues.Line(value, "The domain"));
    }
}
