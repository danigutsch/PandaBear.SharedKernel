using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks a restored YAML file with the reader of the configuration files, which supports a subset of YAML.</summary>
internal static class RestoredYaml
{
    /// <summary>The largest file in bytes, which the reader accepts whatever its characters are.</summary>
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 64;
    private const string Invalid = "The restored file is not valid YAML of the supported subset.";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Returns what is wrong with the content, or <see langword="null"/> when it is one mapping with the declared member.</summary>
    public static string? Problem(byte[] content, RestoreProofDeclaration proof)
    {
        if (content.Length > MaxBytes)
        {
            return "The restored file is larger than 1 MiB, the limit for YAML, so its content is not checked.";
        }

        YamlValue root;
        try
        {
            root = YamlDocument.Read(Utf8.GetString(content), MaxDepth);
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            // WHY: The reader does not tell invalid YAML from YAML that it does not support, and its message can quote the file.
            return Invalid;
        }

        return root switch
        {
            { Kind: not YamlValueKind.Mapping } => "The restored file is not a YAML mapping.",
            _ when Contains(root, static value => value.Kind == YamlValueKind.Alias) => "The restored file has a YAML alias, which is not supported.",
            _ when Contains(root, HasRepeatedKey) => Invalid,
            _ => proof.Member is null ? null : RestoredMember.Problem(root, proof, Children, Value),
        };
    }

    private static bool Contains(YamlValue value, Func<YamlValue, bool> condition) =>
        condition(value)
        || value.Items.Any(item => Contains(item, condition))
        || value.Entries.Any(entry => Contains(entry.Key, condition) || Contains(entry.Value, condition));

    private static bool HasRepeatedKey(YamlValue value)
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        return value.Entries.Any(entry => entry.Key.Kind == YamlValueKind.Scalar && !keys.Add(entry.Key.Text));
    }

    private static IEnumerable<YamlValue> Children(YamlValue value, string segment) => value.Kind switch
    {
        YamlValueKind.Mapping => value.Entries
            .Where(entry => segment == RestoredMember.Any || (entry.Key.Kind == YamlValueKind.Scalar && entry.Key.Text == segment))
            .Select(static entry => entry.Value),
        YamlValueKind.Sequence when segment == RestoredMember.Any => value.Items,
        _ => [],
    };

    private static RestoredValue Value(YamlValue value) => value switch
    {
        { Kind: not YamlValueKind.Scalar } => new RestoredValue(value.Items.Count + value.Entries.Count > 0, null),
        { IsPlain: true, Tag: null, Text: "~" or "null" or "Null" or "NULL" } => default,
        _ => new RestoredValue(!string.IsNullOrWhiteSpace(value.Text), value.Text),
    };
}
