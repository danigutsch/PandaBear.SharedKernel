using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the bounded, versioned root mapping that every OpenCloud declaration starts with.</summary>
internal static class OpenCloudSiteFile
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Reads a declaration file and returns its exact top-level fields after checking <c>version: 1</c>.</summary>
    /// <exception cref="FormatException">The file is missing, oversized, not version 1, tagged, or has other than the declared keys.</exception>
    internal static async Task<Dictionary<string, YamlValue>> Read(string path, string[] required, string[] optional, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 65_536, ct).ConfigureAwait(false) ?? throw Invalid();
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(Utf8.GetString(bytes, offset, bytes.Length - offset)), ["version", .. required], optional);
        return root["version"].IsPlain && Text(root["version"]) == "1" ? root : throw Invalid();
    }

    /// <summary>Reads a trimmed scalar that satisfies <paramref name="accept"/>.</summary>
    /// <exception cref="FormatException">The value is not a usable scalar or is refused by the check.</exception>
    internal static string Scalar(YamlValue value, Func<string, bool> accept)
        => Text(value) is var text && text == text.Trim() && accept(text) ? text : throw Invalid();

    /// <summary>Creates the single failure for every malformed OpenCloud declaration.</summary>
    internal static FormatException Invalid() => new("Invalid OpenCloud declaration.");
}
