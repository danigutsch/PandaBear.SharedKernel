using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Secrets;
using static SharedKernel.Custody.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the rows of a template: a list of mappings that sits under a key of an encrypted file (<c>secret</c>) or of a plain file (<c>file</c>) in the site store.</summary>
internal static class TemplateSource
{
    private const int MaxRows = 10_000;

    /// <summary>Reads the list that <c>from</c> names.</summary>
    /// <exception cref="FormatException">The source is malformed, or what it names is not a list of mappings.</exception>
    /// <exception cref="CustodyRefusalException">There is no site store, or the file cannot be read.</exception>
    internal static IReadOnlyList<Dictionary<string, object?>> Rows(YamlValue from)
    {
        var data = Value(from);
        return data is List<object?> list && list.Count <= MaxRows && list.All(static row => row is Dictionary<string, object?>)
            ? [.. list.Cast<Dictionary<string, object?>>()] : throw new FormatException("A source must name a list of at most 10000 mappings.");
    }

    /// <summary>Reads whatever the source names: a list, a mapping or a scalar.</summary>
    /// <exception cref="FormatException">The source is malformed.</exception>
    /// <exception cref="CustodyRefusalException">There is no site store, or the file cannot be read.</exception>
    internal static object? Value(YamlValue from)
    {
        var fields = Fields(from, [], ["secret", "file"]);
        if (fields.Count != 1)
        {
            throw new FormatException("A source names exactly one of secret and file.");
        }

        var (kind, value) = fields.Single();
        return kind == "secret" ? Encrypted(Text(value)) : Plain(Text(value));
    }

    private static object? Encrypted(string reference)
    {
        var parsed = SecretRef.Create(reference);
        return parsed.IsFailure ? throw new FormatException("A secret source is '<file>#<key path>' with a file named '*.sops.*'.")
            : TemplateData.From(YamlDocument.ResolveAliases(YamlDocument.Read(SiteCustody.ReadEncrypted(parsed.Value))));
    }

    private static object? Plain(string reference)
    {
        var separator = reference.IndexOf('#', StringComparison.Ordinal);
        var path = separator < 0 ? reference : reference[..separator];
        var names = separator < 0 ? [] : reference[(separator + 1)..].Split('.');
        object? current = TemplateData.From(YamlDocument.ResolveAliases(YamlDocument.Read(SiteCustody.ReadPlain(path))));
        foreach (var name in names)
        {
            current = current is Dictionary<string, object?> mapping && mapping.TryGetValue(name, out var next) ? next : throw new FormatException("A file source names a key that is not there.");
        }

        return current;
    }
}
