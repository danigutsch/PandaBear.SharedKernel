using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the bookmark-sync account of one person says about the WebDAV target. It names no credential.</summary>
/// <param name="Group">The group that a person must belong to to receive a profile.</param>
/// <param name="HostLabel">The label under the domain at which the WebDAV server answers.</param>
/// <param name="Label">The account label; the domain is appended in parentheses.</param>
/// <param name="WebDavPath">The path of the person's own space on the server, without a leading slash.</param>
/// <param name="BookmarkFile">The bookmark file inside that space.</param>
/// <param name="OutputDirectory">The repository-relative directory that profiles are written to.</param>
internal sealed partial record BookmarkProfileDeclaration(string Group, string HostLabel, string Label, string WebDavPath, string BookmarkFile, string OutputDirectory)
{
    /// <summary>Reads the <c>bookmarks</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, has an unknown field (a password or token included) or holds an invalid value.</exception>
    internal static BookmarkProfileDeclaration Read(YamlValue node)
    {
        var fields = GeneratorMapping.Read(node, "bookmarks", ["group", "hostLabel", "label", "webdavPath", "bookmarkFile", "outputDirectory"], []);
        var path = GeneratorValues.Line(fields["webdavPath"], "bookmarks.webdavPath");
        var file = GeneratorValues.Path(fields["bookmarkFile"], "bookmarks.bookmarkFile");
        if (!UrlPath().IsMatch(path) || !file.EndsWith(".xbel", StringComparison.Ordinal))
        {
            throw new FormatException("bookmarks.webdavPath must be a URL path without a leading slash and bookmarks.bookmarkFile must end in .xbel.");
        }

        return new(GeneratorValues.Line(fields["group"], "bookmarks.group"), GeneratorValues.Label(fields["hostLabel"], "bookmarks.hostLabel"), GeneratorValues.Line(fields["label"], "bookmarks.label"),
            path, file, GeneratorValues.Path(fields["outputDirectory"], "bookmarks.outputDirectory"));
    }

    [GeneratedRegex("^[A-Za-z0-9._~-]+(/[A-Za-z0-9._~-]+)*/?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlPath();
}
