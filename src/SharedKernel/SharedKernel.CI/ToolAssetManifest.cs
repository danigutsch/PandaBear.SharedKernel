using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>Checks the identifying arguments of a tool assets manifest, writes the manifest, and reads one back.</summary>
internal static partial class ToolAssetManifest
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Throws unless the version, revision and platform are each valid for a manifest and an archive name.</summary>
    /// <param name="version">The package version.</param>
    /// <param name="revision">The library commit, as 40 lowercase hexadecimal characters.</param>
    /// <param name="platform">The runtime identifier.</param>
    /// <exception cref="InvalidOperationException">An argument is not valid.</exception>
    public static void RequireValid(string version, string revision, string platform)
    {
        if (!Version().IsMatch(version))
        {
            throw new InvalidOperationException("The version may contain only letters, digits, '.', and '-'.");
        }

        if (!Revision().IsMatch(revision))
        {
            throw new InvalidOperationException("The revision must be 40 lowercase hexadecimal characters.");
        }

        if (!Platform().IsMatch(platform))
        {
            throw new InvalidOperationException("The platform may contain only lowercase letters, digits, and '-'.");
        }
    }

    /// <summary>Renders the manifest text.</summary>
    /// <param name="revision">The library commit the tool was built from.</param>
    /// <param name="version">The package version.</param>
    /// <param name="platform">The runtime identifier.</param>
    /// <param name="archiveName">The file name of the archive.</param>
    /// <param name="archiveHash">The SHA-256 hash of the archive.</param>
    /// <param name="files">The SHA-256 hash of each packed file by name.</param>
    public static string Create(
        string revision, string version, string platform, string archiveName, string archiveHash, IReadOnlyDictionary<string, string> files)
    {
        var manifest = new JsonObject
        {
            ["libraryRevision"] = revision,
            ["packageVersion"] = version,
            ["platform"] = platform,
            ["archive"] = new JsonObject { [archiveName] = archiveHash },
            ["files"] = new JsonObject(files.Select(static file => KeyValuePair.Create(file.Key, (JsonNode?)file.Value))),
        };
        return manifest.ToJsonString(WriteOptions) + Environment.NewLine;
    }

    /// <summary>Parses manifest text and checks that it lists an archive and files.</summary>
    /// <param name="json">The manifest bytes.</param>
    /// <param name="source">Names the manifest in an error message.</param>
    /// <exception cref="InvalidDataException">The text is not a manifest.</exception>
    public static JsonObject Parse(ReadOnlySpan<byte> json, string source)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json)?.AsObject();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException($"{source} is not a valid tool assets manifest.", exception);
        }

        return root?["archive"] is JsonObject && root["files"] is JsonObject
            ? root
            : throw new InvalidDataException($"{source} is not a valid tool assets manifest: it needs archive and files.");
    }

    [GeneratedRegex("^[A-Za-z0-9.-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Version();

    [GeneratedRegex("^[0-9a-f]{40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Revision();

    [GeneratedRegex("^[a-z0-9-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Platform();
}
