using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared libraries.</summary>
internal static class JellyfinLibraryReader
{
    /// <exception cref="FormatException">A library is incomplete, repeats a name or a folder, or holds an unsupported value.</exception>
    internal static JellyfinLibrary[] Read(YamlValue node)
    {
        var libraries = Items(node).Select(Library).ToArray();
        return libraries.Select(static library => library.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == libraries.Length
            && libraries.Select(static library => library.Path).Distinct(StringComparer.Ordinal).Count() == libraries.Length
                ? libraries : throw JellyfinSiteReader.Invalid("Each library name and folder may be declared once.");
    }

    private static JellyfinLibrary Library(YamlValue node)
    {
        var fields = Fields(node, "name", "collectionType", "path");
        var name = Text(fields["name"]);
        var kind = Text(fields["collectionType"]);
        var path = Text(fields["path"]);
        return name.Length <= 128 && kind.Length <= 32 && kind.All(char.IsAsciiLetterLower) && path.Length <= 1024 && IsAbsolute(path)
            ? new(name, kind, path) : throw JellyfinSiteReader.Invalid("A library needs a name, a lowercase collection type and an absolute folder on the server.");
    }

    // The folder lives on the server, which need not run the same operating system as the tool, so both rooted forms are accepted.
    private static bool IsAbsolute(string path) => path[0] == '/' || (path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/');
}
