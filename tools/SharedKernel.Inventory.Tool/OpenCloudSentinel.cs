using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.OpenCloudSiteFile;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A file that a restored instance must serve with exactly the declared content.</summary>
/// <param name="Path">The file's path inside the account's own space, with segments separated by slashes.</param>
/// <param name="Sha256">The expected SHA-256 digest as 64 lowercase hexadecimal characters.</param>
internal sealed record OpenCloudSentinel(string Path, string Sha256)
{
    /// <summary>Reads the declared sentinel list.</summary>
    /// <exception cref="FormatException">An entry is malformed, repeated or names a path that leaves the account's space.</exception>
    internal static IReadOnlyList<OpenCloudSentinel> ReadAll(YamlValue node)
    {
        var files = Items(node).Select(static item => Read(Fields(item, "path", "sha256"))).ToArray();
        return files.Length <= 64 && files.Select(static file => file.Path).Distinct(StringComparer.Ordinal).Count() == files.Length ? files : throw Invalid();
    }

    private static OpenCloudSentinel Read(Dictionary<string, YamlValue> fields)
        => new(Scalar(fields["path"], static text => text.Length <= 512 && !text.StartsWith('/', StringComparison.Ordinal) && !text.Contains('\\', StringComparison.Ordinal)
                && text.Split('/').All(static segment => segment.Length > 0 && segment is not ("." or "..")) && !text.Any(char.IsControl)),
            Scalar(fields["sha256"], static text => text.Length == 64 && text.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f')));
}
