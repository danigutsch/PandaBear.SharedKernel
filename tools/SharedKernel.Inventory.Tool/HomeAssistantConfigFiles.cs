using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared configuration directory and splits it into the files that go into <c>configuration.yaml</c> and the settings that go to the appliance's store.</summary>
internal static class HomeAssistantConfigFiles
{
    /// <summary>The one file that Home Assistant no longer reads from <c>configuration.yaml</c>; its settings travel to the store instead.</summary>
    internal const string HttpFile = "http.yaml";

    private const string HttpKey = "http";
    private const int MaximumFiles = 64;
    private const int MaximumFileBytes = 256 * 1024;

    /// <summary>Reads every <c>*.yaml</c> file of the directory, by name, so that a file added later is delivered without anybody remembering to list it.</summary>
    /// <exception cref="InvalidDataException">The directory holds too many files, or a file is oversized or not UTF-8.</exception>
    internal static async Task<IReadOnlyDictionary<string, string>> Read(string directory, CancellationToken ct)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var paths = Directory.EnumerateFiles(directory, "*.yaml", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal).ToArray();
        if (paths.Length > MaximumFiles)
        {
            throw new InvalidDataException("The configuration directory holds too many files.");
        }

        foreach (var path in paths)
        {
            var bytes = await BoundedReader.ReadFile(path, MaximumFileBytes, ct).ConfigureAwait(false) ?? throw new InvalidDataException("A configuration file exceeds the input limit.");
            files[Path.GetFileName(path)] = new UTF8Encoding(false, true).GetString(bytes);
        }

        return files;
    }

    /// <summary>The files that go into <c>configuration.yaml</c>: every one but <c>http.yaml</c>.</summary>
    internal static IReadOnlyDictionary<string, string> Deliveries(IReadOnlyDictionary<string, string> desired)
        => desired.Where(static file => file.Key != HttpFile).ToDictionary(static file => file.Key, static file => file.Value, StringComparer.Ordinal);

    /// <summary>The <c>http:</c> mapping, without its key, as the store takes it. A delivery without it would leave a proxy answering with a bare error.</summary>
    /// <exception cref="InvalidDataException">The file is missing or carries no <c>http:</c> mapping.</exception>
    /// <exception cref="FormatException">The YAML is invalid.</exception>
    internal static JsonObject HttpSettings(IReadOnlyDictionary<string, string> desired)
    {
        if (!desired.TryGetValue(HttpFile, out var text))
        {
            throw new InvalidDataException("http.yaml is missing; it declares the proxy that Home Assistant trusts.");
        }

        var document = YamlDocument.Read(text);
        var entry = document.Kind == YamlValueKind.Mapping ? document.Entries.FirstOrDefault(static pair => pair.Key.Text == HttpKey) : default;
        return entry.Value is { Kind: YamlValueKind.Mapping, Entries.Count: > 0 } mapping && HomeAssistantYamlJson.Convert(mapping) is JsonObject settings
            ? settings : throw new InvalidDataException("http.yaml carries no `http:` mapping, so there is nothing to deliver to the HTTP configuration.");
    }
}
