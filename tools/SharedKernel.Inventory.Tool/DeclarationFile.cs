using System.Text.Json.Nodes;
using SharedKernel.ConfigurationFiles;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads every site declaration the same way: at most <see cref="MaxBytes"/> of UTF-8, a leading byte order mark ignored,
/// templates expanded, an untagged root mapping with exactly the declared keys, and <c>version: 1</c>.
/// </summary>
internal static class DeclarationFile
{
    /// <summary>The largest site declaration accepted: 256 KiB.</summary>
    internal const int MaxBytes = 262_144;

    /// <summary>Reads the text of a declaration.</summary>
    /// <exception cref="FormatException">The declaration is larger than 256 KiB or is not valid UTF-8.</exception>
    internal static async Task<string> Text(string path, CancellationToken ct) => await ConfigurationTextFile.Read(path, "The declaration", MaxBytes, ct).ConfigureAwait(false);

    /// <summary>Reads a declaration, expands its templates and returns its exact top-level fields, including the checked <c>version</c>.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="required">The keys the declaration must have besides <c>version</c>.</param>
    /// <param name="optional">The keys the declaration may have.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">The declaration is oversized, not UTF-8, tagged, not version 1 or has other than the declared keys.</exception>
    /// <exception cref="CustodyRefusal">A roster that a template names cannot be read.</exception>
    internal static async Task<Dictionary<string, YamlValue>> Read(string path, string[] required, string[] optional, CancellationToken ct)
        => Root(SiteYaml.Read(await Text(path, ct).ConfigureAwait(false)), required, optional);

    /// <summary>Returns the exact top-level fields of a parsed declaration, including the checked <c>version</c>.</summary>
    /// <exception cref="FormatException">The root is tagged, not version 1 or has other than the declared keys.</exception>
    internal static Dictionary<string, YamlValue> Root(YamlValue document, string[] required, string[] optional)
    {
        var root = Fields(document, ["version", .. required], optional);
        Version(root["version"]);
        return root;
    }

    /// <summary>Reads a declaration as JSON nodes and checks its exact top-level names and <c>version: 1</c>.</summary>
    /// <exception cref="FormatException">The declaration is oversized, not UTF-8, ambiguous, of another version, incomplete or has an unknown name.</exception>
    internal static async Task<JsonObject> ReadNodes(string path, string[] required, string[] optional, CancellationToken ct)
    {
        var root = PolicyNodes.Object(PolicyNodes.FromYaml(await Text(path, ct).ConfigureAwait(false)), "The declaration");
        PolicyNodes.Exact(root, "The declaration", ["version", .. required], optional);
        return IsVersionOne(PolicyNodes.Get(root, "version")) ? root : throw VersionRefused();
    }

    /// <summary>Checks that a declaration's <c>version</c> is the plain scalar <c>1</c>.</summary>
    /// <exception cref="FormatException">The version is anything else.</exception>
    internal static void Version(YamlValue version)
    {
        if (version is not { Kind: YamlValueKind.Scalar, IsPlain: true, Tag: null, Anchor: null, Text: "1" })
        {
            throw VersionRefused();
        }
    }

    /// <summary>Tells whether a JSON <c>version</c> is the number 1.</summary>
    internal static bool IsVersionOne(JsonNode? version) => version is JsonValue value && value.TryGetValue<long>(out var number) && number == 1;

    private static FormatException VersionRefused() => new("Only version 1 is supported.");
}
