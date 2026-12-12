using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Custody;

/// <summary>Checks the root of every versioned declaration the same way: an untagged mapping with exactly the declared keys and <c>version: 1</c>.</summary>
internal static class DeclarationRoot
{
    /// <summary>Returns the exact top-level fields of a parsed declaration, including the checked <c>version</c>.</summary>
    /// <param name="document">The parsed declaration.</param>
    /// <param name="required">The keys the declaration must have besides <c>version</c>.</param>
    /// <param name="optional">The keys the declaration may have.</param>
    /// <exception cref="FormatException">The root is tagged, not version 1 or has other than the declared keys.</exception>
    internal static Dictionary<string, YamlValue> Read(YamlValue document, string[] required, string[] optional)
    {
        var root = Fields(document, ["version", .. required], optional);
        Version(root["version"]);
        return root;
    }

    /// <summary>Checks that a declaration's <c>version</c> is the plain scalar <c>1</c>.</summary>
    /// <exception cref="FormatException">The version is anything else, with the message <c>Only version 1 is supported.</c></exception>
    internal static void Version(YamlValue version)
    {
        if (version is not { Kind: YamlValueKind.Scalar, IsPlain: true, Tag: null, Anchor: null, Text: "1" })
        {
            throw Refused();
        }
    }

    /// <summary>Creates the failure for a declaration of another version.</summary>
    internal static FormatException Refused() => new("Only version 1 is supported.");
}
