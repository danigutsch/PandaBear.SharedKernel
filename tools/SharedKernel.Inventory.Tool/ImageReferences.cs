using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the image references that one file holds, with where each is written.</summary>
internal static partial class ImageReferences
{
    /// <summary>Reads every reference of a file of the given kind.</summary>
    /// <param name="source">The declared source: the shape of the file and the key names that a declaration supplies.</param>
    /// <param name="file">The repository-relative path that verdicts name.</param>
    /// <param name="text">The text of the file.</param>
    /// <exception cref="FormatException">The file is YAML that the in-house reader cannot read, or it uses a tag or a merge key.</exception>
    internal static IReadOnlyList<ImageReference> Read(ImageSource source, string file, string text)
    {
        if (source.Kind == ImageSourceKind.Containerfile)
        {
            return Containerfile(file, text);
        }

        var root = ComposeYaml.Parse(text);
        var found = new List<ImageReference>();
        switch (source.Kind)
        {
            case ImageSourceKind.Catalog:
                Catalog(root, file, text, source, found);
                break;
            case ImageSourceKind.Variables:
                foreach (var (key, value) in root.Entries.Where(entry => IsImageVariable(entry.Key, source.Prefix ?? string.Empty, source.Suffix)))
                {
                    Add(found, file, text, value);
                }

                break;
            default:
                foreach (var (_, service) in ComposeYaml.Get(root, "services")?.Entries ?? [])
                {
                    Add(found, file, text, ComposeYaml.Get(service, "image"));
                }

                break;
        }

        return found;
    }

    private static bool IsImageVariable(YamlValue key, string prefix, string suffix)
        => key.Kind == YamlValueKind.Scalar && key.Text.Length >= prefix.Length + suffix.Length && key.Text.StartsWith(prefix, StringComparison.Ordinal)
            && key.Text.EndsWith(suffix, StringComparison.Ordinal) && key.Text.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static void Add(List<ImageReference> found, string file, string text, YamlValue? value)
    {
        if (value is not { Kind: YamlValueKind.Scalar } || ComposeYaml.IsNull(value))
        {
            return;
        }

        var (repository, tag, digest) = ImageName.SplitReference(value.Text);
        found.Add(new(file, ComposeYaml.Line(text, value.Start), repository, tag, digest, value.Start, value.End, value.IsPlain ? null : text[value.Start], false, tag.Length > 0 ? repository + ":" : repository));
    }

    private static void Catalog(YamlValue node, string file, string text, ImageSource source, List<ImageReference> found)
    {
        if (ComposeYaml.Get(node, source.RepositoryKey) is { Kind: YamlValueKind.Scalar } repository && ComposeYaml.Get(node, source.TagKey) is { Kind: YamlValueKind.Scalar } tagValue
            && !ComposeYaml.IsNull(tagValue) && !ComposeYaml.IsNull(repository))
        {
            var at = tagValue.Text.IndexOf('@', StringComparison.Ordinal);
            var (tag, digest) = at < 0 ? (tagValue.Text, string.Empty) : (tagValue.Text[..at], tagValue.Text[(at + 1)..]);
            found.Add(new(file, ComposeYaml.Line(text, tagValue.Start), repository.Text, tag, digest, tagValue.Start, tagValue.End, tagValue.IsPlain ? null : text[tagValue.Start], true, string.Empty));
        }

        foreach (var child in node.Entries.Select(static entry => entry.Value).Concat(node.Items))
        {
            Catalog(child, file, text, source, found);
        }
    }

    private static List<ImageReference> Containerfile(string file, string text)
    {
        var found = new List<ImageReference>();
        var stages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match line in FromLine().Matches(text))
        {
            var tokens = Word().Matches(line.Groups["rest"].Value).Where(static word => !word.Value.StartsWith("--", StringComparison.Ordinal)).ToArray();
            if (tokens.Length == 0)
            {
                continue;
            }

            var reference = tokens[0];
            var local = reference.Value.Equals("scratch", StringComparison.OrdinalIgnoreCase) || stages.Contains(reference.Value);
            if (tokens.Length >= 3 && tokens[1].Value.Equals("AS", StringComparison.OrdinalIgnoreCase))
            {
                stages.Add(tokens[2].Value);
            }

            if (local)
            {
                continue;
            }

            var start = line.Groups["rest"].Index + reference.Index;
            var (repository, tag, digest) = ImageName.SplitReference(reference.Value);
            found.Add(new(file, ComposeYaml.Line(text, start), repository, tag, digest, start, start + reference.Length, null, false, tag.Length > 0 ? repository + ":" : repository));
        }

        return found;
    }

    [GeneratedRegex(@"^[ \t]*FROM[ \t]+(?<rest>[^\r\n]*)", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FromLine();

    [GeneratedRegex(@"\S+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Word();
}
