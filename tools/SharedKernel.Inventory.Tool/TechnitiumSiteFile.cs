using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the bounded, versioned root mapping shared by the Technitium policy declarations.</summary>
internal static class TechnitiumSiteFile
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Reads a declaration file and returns its exact top-level fields, including the checked <c>version: 1</c>.</summary>
    /// <exception cref="FormatException">The file is missing, oversized, not version 1, tagged or has other than the exact keys.</exception>
    internal static async Task<Dictionary<string, YamlValue>> Read(string path, CancellationToken ct, params string[] keys)
    {
        var bytes = await BoundedReader.ReadFile(path, 65_536, ct).ConfigureAwait(false) ?? throw Invalid();
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(Utf8.GetString(bytes, offset, bytes.Length - offset)), keys);
        return root["version"].IsPlain && Text(root["version"]) == "1" ? root : throw Invalid();
    }

    /// <summary>Reads a block or flow sequence of nonempty scalars; an absent or null list is not accepted.</summary>
    /// <exception cref="FormatException">The node is not an untagged sequence of usable scalars.</exception>
    internal static List<string> Strings(YamlValue node)
        => node.Kind == YamlValueKind.Sequence && node.Tag is null && node.Anchor is null ? [.. node.Items.Select(Text)] : throw Invalid();

    /// <summary>Checks an environment-variable name used as a credential reference.</summary>
    /// <exception cref="FormatException">The reference is not a portable environment-variable name.</exception>
    internal static string Reference(YamlValue node)
    {
        var name = Text(node);
        return (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? name : throw Invalid();
    }

    /// <summary>Creates the single failure for every malformed declaration.</summary>
    internal static FormatException Invalid() => new("Invalid Technitium site declaration.");
}
