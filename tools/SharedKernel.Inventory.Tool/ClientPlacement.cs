using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Where each service runs, read back out of the two files that deploy it, so the table cannot describe a deploy that is not the declared one.</summary>
/// <param name="Apps">The names of the appliance's managed apps, excluding disabled fallbacks.</param>
/// <param name="Standby">The names of the stacks that the standby machine runs, excluding stacks declared absent.</param>
internal sealed record ClientPlacement(IReadOnlySet<string> Apps, IReadOnlySet<string> Standby)
{
    private static readonly string[] FalseWords = ["false", "False", "FALSE", "no", "No", "NO", "off", "Off", "OFF"];

    /// <summary>Reads both files.</summary>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="FormatException">A file is not YAML that the reader supports, or an entry has no name.</exception>
    internal static async Task<ClientPlacement> Read(string directory, ClientMatrixDeclaration declaration, CancellationToken ct)
    {
        var apps = await GeneratorInputs.Yaml(directory, declaration.AppsFile, ct).ConfigureAwait(false);
        var standby = await GeneratorInputs.Yaml(directory, declaration.StandbyFile, ct).ConfigureAwait(false);
        var placement = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in GeneratorMapping.Find(apps, "truenas_app_placement")?.Entries ?? [])
        {
            placement[key.Text] = value.Text;
        }

        var managed = Items(apps, "truenas_apps").Where(app => !(IsFalse(GeneratorMapping.Find(app, "manage")) && placement.GetValueOrDefault(Name(app)) == "standby")).Select(Name);
        var running = Items(standby, "standby_stacks").Where(IsRunning).Select(Name);
        return new(managed.ToHashSet(StringComparer.Ordinal), running.ToHashSet(StringComparer.Ordinal));
    }

    private static IEnumerable<YamlValue> Items(YamlValue root, string field)
        => GeneratorMapping.Find(root, field) is { } node && node.Kind != YamlValueKind.Scalar ? GeneratorMapping.List(node, field) : [];

    private static bool IsRunning(YamlValue stack)
        => stack.Kind == YamlValueKind.Mapping && GeneratorMapping.Find(stack, "state")?.Text != "absent" && GeneratorMapping.Find(stack, "name") is { Kind: YamlValueKind.Scalar, Text.Length: > 0 };

    private static bool IsFalse(YamlValue? value) => value is { Kind: YamlValueKind.Scalar, IsPlain: true } && FalseWords.Contains(value.Text);

    private static string Name(YamlValue item)
        => GeneratorMapping.Find(item, "name") is { Kind: YamlValueKind.Scalar, Text.Length: > 0 } name ? name.Text : throw new FormatException("A deployed app or stack has no name.");
}
