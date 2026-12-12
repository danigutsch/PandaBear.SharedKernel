using SharedKernel.ConfigurationFiles;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;
using SharedKernel.Secrets;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The versioned document that maps each credential name a declaration references to the place its value is kept.</summary>
/// <param name="Sources">The sources by credential name.</param>
/// <param name="Patterns">Sources for every name that starts with a prefix, such as one password per person, by prefix; the secret holds <c>{name}</c> for the rest of the name.</param>
/// <param name="Policy">The store-relative path of the site declaration whose recipient policy every encrypted file must satisfy, or <see langword="null"/>.</param>
internal sealed record CredentialMap(IReadOnlyDictionary<string, CredentialSource> Sources, RepositoryPath? Policy = null, IReadOnlyDictionary<string, CredentialPattern>? Patterns = null)
{
    /// <summary>The largest credentials document accepted: 64 KiB. It names sources only, so it stays smaller than a declaration.</summary>
    private const int MaxBytes = 65_536;
    private const int MaxNameLength = 128;
    private const int MaxRevisionLength = 200;

    /// <summary>Reads and validates the whole document.</summary>
    /// <exception cref="FormatException">The document is oversized, incomplete, ambiguous or holds an unknown or invalid value.</exception>
    /// <exception cref="IOException">The document cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The document cannot be opened.</exception>
    internal static async Task<CredentialMap> Read(string path, CancellationToken ct)
    {
        var text = await ConfigurationTextFile.Read(path, "The credentials document", MaxBytes, ct).ConfigureAwait(false);
        var root = DeclarationFile.Root(YamlDocument.Read(text), [], ["credentials", "policy"]);

        var sources = new Dictionary<string, CredentialSource>(StringComparer.Ordinal);
        var patterns = new Dictionary<string, CredentialPattern>(StringComparer.Ordinal);
        if (root.TryGetValue("credentials", out var section))
        {
            ReadSection(section, sources, patterns);
        }

        RepositoryPath? policy = null;
        if (root.TryGetValue("policy", out var declared))
        {
            policy = RepositoryPath.TryParse(Text(declared), out var parsed) ? parsed : throw new FormatException("policy is a relative path of the site declaration inside the store.");
        }

        return new(sources, policy, patterns);
    }

    private static void ReadSection(YamlValue section, Dictionary<string, CredentialSource> sources, Dictionary<string, CredentialPattern> patterns)
    {
        if (section.Kind != YamlValueKind.Mapping || section.Tag is not null || section.Anchor is not null)
        {
            throw new FormatException("credentials must be a mapping.");
        }

        foreach (var (key, value) in section.Entries)
        {
            var name = Text(key);
            if (name.Length > 1 && name[^1] == '*')
            {
                if (!patterns.TryAdd(name[..^1], ReadPattern(value)) || name.Length > MaxNameLength || name.Any(static c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '*')))
                {
                    throw new FormatException("A credential prefix is unique, made of letters, digits and underscores, and ends with an asterisk.");
                }

                continue;
            }

            if (name.Length > MaxNameLength || name.Contains('=', StringComparison.Ordinal) || name.Any(char.IsWhiteSpace) || !sources.TryAdd(name, ReadSource(value)))
            {
                throw new FormatException("A credential name must be unique and name an environment variable, not hold a credential.");
            }
        }
    }

    private static CredentialPattern ReadPattern(YamlValue node)
    {
        var fields = Fields(node, ["secret"], ["revision", "optional"]);
        var template = Text(fields["secret"]);
        if (template.Split("{name}").Length != 2 || SecretRef.Create(template.Replace("{name}", "x", StringComparison.Ordinal)).IsFailure)
        {
            throw new FormatException("A prefix secret is '<file>#<key path>' with {name} once and a file named '*.sops.*'.");
        }

        return new(template, fields.TryGetValue("revision", out var revision) ? Revision(Text(revision)) : null, fields.TryGetValue("optional", out var optional) && Flag(optional));
    }

    private static CredentialSource ReadSource(YamlValue node)
    {
        var fields = Fields(node, [], ["env", "secret", "revision", "optional"]);
        var hasEnvironment = fields.TryGetValue("env", out var environment);
        var hasSecret = fields.TryGetValue("secret", out var secret);
        if (hasEnvironment == hasSecret || (!hasSecret && fields.ContainsKey("revision")))
        {
            throw new FormatException("A credential names exactly one of env and secret, and a revision only with a secret.");
        }

        var reference = hasSecret ? SecretRef.Create(Text(secret!)) : default;
        if (hasSecret && reference.IsFailure)
        {
            throw new FormatException("A secret is '<file>#<key path>' with a file named '*.sops.*'.");
        }

        return new(hasEnvironment ? Text(environment!) : null, (hasSecret ? reference.Value : null), fields.TryGetValue("revision", out var revision) ? Revision(Text(revision)) : null,
            fields.TryGetValue("optional", out var optional) && Flag(optional));
    }

    private static string Revision(string value)
        => value.Length <= MaxRevisionLength && value[0] != '-' && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '/' or '@' or '^' or '~' or '{' or '}' or '+' or ',' or '-')
            ? value : throw new FormatException("A revision is a plain revision name such as HEAD, a branch or a commit.");
}
