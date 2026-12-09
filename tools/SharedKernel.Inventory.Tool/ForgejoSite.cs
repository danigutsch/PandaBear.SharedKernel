using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Forgejo;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one Forgejo instance, its API token reference, and what to govern on it.</summary>
/// <param name="Server">The instance origin; HTTPS, or plain HTTP only for a loopback address.</param>
/// <param name="TokenReference">The name of the environment variable that holds the API token; the declaration never holds the token.</param>
/// <param name="Rules">The declared branch protection, or <see langword="null"/> when the declaration has no <c>protection</c> section.</param>
/// <param name="Unprotected">Repositories that are exempt from protection, each with its reason.</param>
/// <param name="Owners">The declared team membership, or <see langword="null"/> when the declaration has no <c>access</c> section.</param>
internal sealed record ForgejoSite(Uri Server, string TokenReference, IReadOnlyList<ForgejoRule>? Rules,
    IReadOnlyList<ForgejoUnprotectedRepository> Unprotected, ForgejoOwnersDeclaration? Owners)
{
    private const int MaxLength = 128;

    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<ForgejoSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw Invalid("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(YamlDocument.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "server", "tokenRef"], ["protection", "access"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw Invalid("Only version 1 is supported.");
        }

        var reference = Text(root["tokenRef"]);
        if (reference.Contains('=', StringComparison.Ordinal) || reference.Any(char.IsWhiteSpace))
        {
            throw Invalid("tokenRef must name an environment variable, not hold a token.");
        }

        var rules = default(IReadOnlyList<ForgejoRule>);
        IReadOnlyList<ForgejoUnprotectedRepository> unprotected = [];
        if (root.TryGetValue("protection", out var protection))
        {
            (rules, unprotected) = ReadProtection(protection);
        }

        var owners = root.TryGetValue("access", out var access) ? ReadOwners(access) : null;
        return new(Origin(Text(root["server"])), reference, rules, unprotected, owners);
    }

    private static (IReadOnlyList<ForgejoRule>, IReadOnlyList<ForgejoUnprotectedRepository>) ReadProtection(YamlValue node)
    {
        var section = Fields(node, ["repos"], ["unprotected"]);
        var rules = new List<ForgejoRule>();
        foreach (var entry in Items(section["repos"]))
        {
            rules.Add(ReadRule(entry));
        }

        var exempt = new List<ForgejoUnprotectedRepository>();
        foreach (var entry in section.TryGetValue("unprotected", out var list) ? Items(list) : [])
        {
            var fields = Fields(entry, "repo", "reason");
            exempt.Add(new(RepositoryName(fields["repo"]), Bounded(fields["reason"], "An exemption needs a reason.")));
        }

        var names = rules.Select(static rule => rule.Repository).Concat(exempt.Select(static entry => entry.Repository)).ToArray();
        if (rules.Count == 0 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
        {
            throw Invalid("protection.repos must list at least one repository, and no repository may appear twice or be both protected and exempt.");
        }

        return (rules, exempt);
    }

    private static ForgejoRule ReadRule(YamlValue node)
    {
        var fields = Fields(node, ["repo"], ["branch", "statusChecks", "requiredApprovals", "enablePush", "applyToAdmins", "blockOnOutdatedBranch",
            "dismissStaleApprovals", "blockOnRejectedReviews", "requireSignedCommits", "deleteBranchAfterMerge"]);
        var contexts = fields.TryGetValue("statusChecks", out var list) ? Items(list).Select(static item => Bounded(item, "A status check context is invalid.")).ToArray() : [];
        var approvals = fields.TryGetValue("requiredApprovals", out var count) ? Count(count, 100) : 0;
        var applyToAdmins = !fields.TryGetValue("applyToAdmins", out var admins) || Flag(admins);
        if (!applyToAdmins)
        {
            throw Invalid("applyToAdmins must be true: a rule that exempts the people who merge is not protection.");
        }

        if (contexts.Length == 0 && approvals == 0)
        {
            throw Invalid("A rule needs a status check or a required approval, or the repository belongs under unprotected with a reason.");
        }

        if (contexts.Distinct(StringComparer.Ordinal).Count() != contexts.Length)
        {
            throw Invalid("A status check context is listed twice.");
        }

        return new(RepositoryName(fields["repo"]), fields.TryGetValue("branch", out var branch) ? Branch(branch) : "main", contexts,
            Option(fields, "enablePush", false), approvals, applyToAdmins, Option(fields, "blockOnOutdatedBranch", false),
            Option(fields, "dismissStaleApprovals", true), Option(fields, "blockOnRejectedReviews", true), Option(fields, "requireSignedCommits", false),
            Option(fields, "deleteBranchAfterMerge", false));
    }

    private static ForgejoOwnersDeclaration ReadOwners(YamlValue node)
    {
        var fields = Fields(node, ["organization", "admins"], ["team"]);
        var members = Items(fields["admins"]).Select(static item => Login(item)).ToArray();
        if (members.Length == 0 || members.Distinct(StringComparer.OrdinalIgnoreCase).Count() != members.Length)
        {
            throw Invalid("access.admins must list at least one login, each once.");
        }

        return new(Login(fields["organization"]), fields.TryGetValue("team", out var team) ? Login(team) : "Owners", members);
    }

    private static bool Option(Dictionary<string, YamlValue> fields, string name, bool fallback) => fields.TryGetValue(name, out var value) ? Flag(value) : fallback;

    private static string RepositoryName(YamlValue value)
        => ForgejoRepositoryName.TryParse(Text(value), out _, out _) && Text(value).Length <= MaxLength ? Text(value) : throw Invalid("A repository must be owner/name.");

    private static string Branch(YamlValue value)
        => Text(value) is { Length: <= MaxLength } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '/') && !name.StartsWith('/', StringComparison.Ordinal)
            && !name.EndsWith('/', StringComparison.Ordinal) && !name.Contains("..", StringComparison.Ordinal) ? name : throw Invalid("A branch name is invalid.");

    private static string Login(YamlValue value)
        => Text(value) is { Length: <= 40 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ? name : throw Invalid("A login, organization or team name is invalid.");

    private static string Bounded(YamlValue value, string message) => Text(value) is { Length: <= 256 } text && text == text.Trim() ? text : throw Invalid(message);

    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw Invalid("server must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");

    private static FormatException Invalid(string message) => new(message);
}
