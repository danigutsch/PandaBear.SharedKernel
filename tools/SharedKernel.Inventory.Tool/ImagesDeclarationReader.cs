using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the sections of an images declaration: the pins, the published record and the parity contract.</summary>
internal static partial class ImagesDeclarationReader
{
    private const int MaxEntries = 200;

    /// <summary>Reads the <c>pins</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, holds an unknown key, or names an invalid path, kind or allowance.</exception>
    internal static ImagePinsSection Pins(YamlValue node)
    {
        var fields = Fields(node, ["sources"], ["exceptions"]);
        var sources = Bounded(Items(fields["sources"]).Select(Source).ToArray());
        var exceptions = fields.TryGetValue("exceptions", out var listed) ? Bounded(Items(listed).Select(item => Allowance(item, "repository")).ToArray()) : [];
        return sources.Count == 0 ? throw new FormatException("Declare at least one source of image references.") : new(sources, exceptions);
    }

    /// <summary>Reads the <c>published</c> section: the file that records the published images.</summary>
    /// <exception cref="FormatException">The section is incomplete or the file reference is invalid.</exception>
    internal static string Published(YamlValue node) => FileReference(Fields(node, "file")["file"]);

    /// <summary>Reads the <c>parity</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, holds an unknown key, or names an invalid path, variable or allowance.</exception>
    internal static ImageParitySection Parity(YamlValue node)
    {
        var fields = Fields(node, ["composeRoot", "dataRootVariable", "stopGraceSeconds"], ["catalog", "configOnly"]);
        var variable = Text(fields["dataRootVariable"]);
        return !VariableName().IsMatch(variable)
            ? throw new FormatException("dataRootVariable must name an environment variable.")
            : new(FileReference(fields["composeRoot"]), variable, Optional(fields, "catalog", ParityCatalog), StopGrace(fields["stopGraceSeconds"]),
                fields.TryGetValue("configOnly", out var listed) ? Bounded(Items(listed).Select(item => Allowance(item, "name")).ToArray()) : []);
    }

    private static Dictionary<string, int> StopGrace(YamlValue node)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null)
        {
            throw new FormatException("stopGraceSeconds must be a mapping from an image name to seconds; {} names no stateful image.");
        }

        var floors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in node.Entries)
        {
            var seconds = Count(value, 3600);
            if (seconds == 0 || Text(key).Contains('/', StringComparison.Ordinal) || !floors.TryAdd(Text(key), seconds))
            {
                throw new FormatException("stopGraceSeconds names each image once, by the last segment of its repository, with 1 to 3600 seconds.");
            }
        }

        return floors;
    }

    private static ImageCatalog ParityCatalog(YamlValue node)
    {
        var fields = Fields(node, ["file", "list", "sections", "selector"], ["name", "stackSuffix"]);
        return new(FileReference(fields["file"]), Key(fields["list"]), fields.TryGetValue("name", out var name) ? Key(name) : "name", Key(fields["sections"]), Key(fields["selector"]),
            fields.TryGetValue("stackSuffix", out var suffix) ? Text(suffix) is { Length: <= 64 } text && !text.Any(char.IsWhiteSpace) ? text : throw new FormatException("A stack suffix is one word.") : null);
    }

    private static ImageSource Source(YamlValue node)
    {
        var kind = Text(Fields(node, ["kind"], ["file", "directory", "name", "prefix", "suffix", "repositoryKey", "tagKey"])["kind"]) switch
        {
            "compose" => ImageSourceKind.Compose,
            "composeTree" => ImageSourceKind.ComposeTree,
            "catalog" => ImageSourceKind.Catalog,
            "variables" => ImageSourceKind.Variables,
            "containerfile" => ImageSourceKind.Containerfile,
            _ => throw new FormatException("A source kind is compose, composeTree, catalog, variables or containerfile.")
        };
        return kind switch
        {
            ImageSourceKind.ComposeTree => TreeSource(node),
            ImageSourceKind.Variables => Variables(node),
            ImageSourceKind.Catalog => Catalog(node),
            _ => new(kind, FileReference(Fields(node, "kind", "file")["file"]), null, null)
        };
    }

    private static ImageSource TreeSource(YamlValue node)
    {
        var fields = Fields(node, ["kind", "directory"], ["name"]);
        var name = fields.TryGetValue("name", out var value) ? Text(value) : "compose.yaml";
        return name.Contains('/', StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal) || name is "." or ".."
            ? throw new FormatException("A tree file name is one name, not a path.")
            : new(ImageSourceKind.ComposeTree, FileReference(fields["directory"]), name, null);
    }

    private static ImageSource Variables(YamlValue node)
    {
        var fields = Fields(node, ["kind", "file", "prefix"], ["suffix"]);
        var prefix = Text(fields["prefix"]);
        return VariablePrefix().IsMatch(prefix)
            ? new(ImageSourceKind.Variables, FileReference(fields["file"]), null, prefix, fields.TryGetValue("suffix", out var suffix) ? Key(suffix) : "image")
            : throw new FormatException("A variable prefix holds letters, digits and underscores.");
    }

    private static ImageSource Catalog(YamlValue node)
    {
        var fields = Fields(node, ["kind", "file"], ["repositoryKey", "tagKey"]);
        return new(ImageSourceKind.Catalog, FileReference(fields["file"]), null, null, "image", fields.TryGetValue("repositoryKey", out var repository) ? Key(repository) : "repository",
            fields.TryGetValue("tagKey", out var tag) ? Key(tag) : "tag");
    }

    /// <summary>Reads a plain one-line key name that a declaration uses to find a value in a file.</summary>
    /// <exception cref="FormatException">The value holds anything but letters, digits, <c>_</c>, <c>-</c> and <c>.</c>, or is longer than 128 characters.</exception>
    private static string Key(YamlValue value)
        => Text(value) is { } key && KeyName().IsMatch(key) ? key : throw new FormatException("A key name is a plain one-line key of letters, digits, '_', '-' and '.'.");


    private static ImageAllowance Allowance(YamlValue node, string nameKey)
    {
        var fields = Fields(node, nameKey, "reason");
        return new(Text(fields[nameKey]) is { Length: <= 253 } name && !name.Any(char.IsWhiteSpace) ? name : throw new FormatException("An exception names one value without white space."), Text(fields["reason"]));
    }

    private static IReadOnlyList<T> Bounded<T>(IReadOnlyList<T> list)
        => list.Count <= MaxEntries ? list : throw new FormatException($"A list holds at most {MaxEntries} entries.");

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,128}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyName();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VariableName();

    [GeneratedRegex("^[A-Za-z0-9_]{0,64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VariablePrefix();
}
