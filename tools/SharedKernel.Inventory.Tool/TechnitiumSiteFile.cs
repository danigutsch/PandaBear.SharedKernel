using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the lists and credential references shared by the Technitium policy declarations.</summary>
internal static class TechnitiumSiteFile
{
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
