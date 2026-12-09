using System.Text;
using SharpYaml;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads site-owned primary DNS zones from a native Technitium desired-state declaration.</summary>
public static class TechnitiumRecordFile
{
    private static readonly UTF8Encoding Encoding = new(false, true);

    /// <summary>Reads a UTF-8 declaration, bounded to one MiB, and validates every record before a server is contacted.</summary>
    /// <param name="path">The native declaration supplied by the site.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Validated zones or a diagnostic that omits record and credential values.</returns>
    public static async Task<Result<IReadOnlyList<PrimaryDnsZone>>> ReadFile(string path, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(path, 1_048_576, ct).ConfigureAwait(false);
            if (bytes is null)
            {
                return Result.Error<IReadOnlyList<PrimaryDnsZone>>("DNS record declarations are limited to one MiB.");
            }

            var offset = bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble) ? 3 : 0;
            var root = YamlDocumentReader.Read(Encoding.GetString(bytes, offset, bytes.Length - offset), allowNullValues: true);
            return Result.Ok(TechnitiumRecordSchema.Read(root));
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException or FormatException or YamlException)
        {
            return Result.Error<IReadOnlyList<PrimaryDnsZone>>("Invalid DNS declaration. Check the schema, names, unique records, native data and TTLs.");
        }
    }
}
