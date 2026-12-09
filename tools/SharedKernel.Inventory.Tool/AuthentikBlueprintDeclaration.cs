using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The blueprint instances that this site stages and expects Authentik to import successfully.</summary>
/// <param name="Prefix">The path prefix that identifies the site's own blueprints. Authentik's <c>system/</c> blueprints are its own business and are never touched.</param>
/// <param name="Instances">The declared blueprint paths, each beginning with <paramref name="Prefix"/>.</param>
internal sealed record AuthentikBlueprintDeclaration(string Prefix, IReadOnlyList<string> Instances)
{
    private const int MaxLength = 200;

    /// <summary>Reads the <c>blueprints</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous, unknown, or names a path outside the prefix.</exception>
    internal static AuthentikBlueprintDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, ["instances"], ["pathPrefix"]);
        var prefix = fields.TryGetValue("pathPrefix", out var value) ? Text(value) : "custom/";
        if (!IsPath(prefix) || !prefix.EndsWith('/', StringComparison.Ordinal) || prefix.StartsWith('/', StringComparison.Ordinal))
        {
            throw new FormatException("blueprints.pathPrefix must be a relative path that ends in a slash.");
        }

        var instances = Items(fields["instances"]).Select(static item => Text(item)).ToArray();
        if (instances.Length == 0 || instances.Distinct(StringComparer.Ordinal).Count() != instances.Length
            || instances.Any(path => !IsPath(path) || path.EndsWith('/', StringComparison.Ordinal) || !path.StartsWith(prefix, StringComparison.Ordinal) || path.Length == prefix.Length))
        {
            throw new FormatException("blueprints.instances must list at least one path, each once, each a file beneath the prefix.");
        }

        return new(prefix, instances);
    }

    private static bool IsPath(string path)
        => path.Length <= MaxLength && !path.Contains("..", StringComparison.Ordinal) && !path.Contains("//", StringComparison.Ordinal)
            && path.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '/');
}
