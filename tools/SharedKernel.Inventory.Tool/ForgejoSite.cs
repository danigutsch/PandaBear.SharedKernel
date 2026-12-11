using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.Forgejo;
using SharedKernel.IO;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one Forgejo instance, its API token reference, and what to govern on it.</summary>
/// <param name="Server">The instance origin; HTTPS, or plain HTTP only for a loopback address.</param>
/// <param name="Operator">The site administrator account and the environment variable that holds its token.</param>
/// <param name="Delegate">The non-administrator account for commands that need only repository or organization owner rights, or <see langword="null"/> when none is declared.</param>
/// <param name="Rules">The declared branch protection, or <see langword="null"/> when the declaration has no <c>protection</c> section.</param>
/// <param name="Unprotected">Repositories that are exempt from protection, each with its reason.</param>
/// <param name="Owners">The declared team membership and SSH keys, or <see langword="null"/> when the declaration has no <c>access</c> section.</param>
/// <param name="KnownOverrides">The merges that were looked at and explained, which the override audit excuses.</param>
/// <param name="Runners">The declared Actions runner registrations, or <see langword="null"/> when the declaration has no <c>runners</c> section.</param>
internal sealed record ForgejoSite(Uri Server, AccountCredential Operator, AccountCredential? Delegate, IReadOnlyList<ForgejoRule>? Rules,
    IReadOnlyList<ForgejoUnprotectedRepository> Unprotected, ForgejoOwnersDeclaration? Owners, IReadOnlyList<ForgejoKnownOverride> KnownOverrides,
    ForgejoRunnersDeclaration? Runners = null)
{
    private const int MaxLength = 128;

    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<ForgejoSite> Read(string path, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw Invalid("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = Fields(SiteYaml.Read(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), ["version", "server", "operator"], ["delegate", "protection", "access", "runners"]);
        if (!root["version"].IsPlain || Text(root["version"]) != "1")
        {
            throw Invalid("Only version 1 is supported.");
        }

        var rules = default(IReadOnlyList<ForgejoRule>);
        IReadOnlyList<ForgejoUnprotectedRepository> unprotected = [];
        IReadOnlyList<ForgejoKnownOverride> known = [];
        if (root.TryGetValue("protection", out var protection))
        {
            (rules, unprotected, known) = ReadProtection(protection);
        }

        var owners = root.TryGetValue("access", out var access) ? ReadOwners(access) : null;
        var runners = root.TryGetValue("runners", out var runnerNode) ? ForgejoRunnersDeclaration.Read(runnerNode) : null;
        var operatorAccount = AccountCredential.Read(root["operator"]);
        var delegated = root.TryGetValue("delegate", out var delegateNode) ? AccountCredential.Read(delegateNode) : null;
        if (delegated is not null && string.Equals(delegated.Account, operatorAccount.Account, StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid("delegate must name a different account than operator.");
        }

        return new(Origin(Text(root["server"])), operatorAccount, delegated, rules, unprotected, owners, known, runners);
    }

    private static (IReadOnlyList<ForgejoRule>, IReadOnlyList<ForgejoUnprotectedRepository>, IReadOnlyList<ForgejoKnownOverride>) ReadProtection(YamlValue node)
    {
        var section = Fields(node, ["repos"], ["unprotected", "knownOverrides"]);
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

        return (rules, exempt, section.TryGetValue("knownOverrides", out var known) ? ForgejoKnownOverride.Read(known) : []);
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
        var fields = Fields(node, ["organization", "admins"], ["team", "keys"]);
        var members = Items(fields["admins"]).Select(static item => Login(item)).ToArray();
        if (members.Length == 0 || members.Distinct(StringComparer.OrdinalIgnoreCase).Count() != members.Length)
        {
            throw Invalid("access.admins must list at least one login, each once.");
        }

        return new(Login(fields["organization"]), fields.TryGetValue("team", out var team) ? Login(team) : "Owners", members,
            fields.TryGetValue("keys", out var keys) ? ForgejoPersonKeys.Read(keys) : []);
    }

    private static bool Option(Dictionary<string, YamlValue> fields, string name, bool fallback) => fields.TryGetValue(name, out var value) ? Flag(value) : fallback;

    /// <summary>Reads an <c>owner/name</c> repository name.</summary>
    /// <exception cref="FormatException">The value is not a repository name.</exception>
    internal static string RepositoryName(YamlValue value)
        => ForgejoRepositoryName.TryParse(Text(value), out _, out _) && Text(value).Length <= MaxLength ? Text(value) : throw Invalid("A repository must be owner/name.");

    private static string Branch(YamlValue value)
        => Text(value) is { Length: <= MaxLength } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '/') && !name.StartsWith('/', StringComparison.Ordinal)
            && !name.EndsWith('/', StringComparison.Ordinal) && !name.Contains("..", StringComparison.Ordinal) ? name : throw Invalid("A branch name is invalid.");

    /// <summary>Reads a login, organization or team name.</summary>
    /// <exception cref="FormatException">The value is not a valid name.</exception>
    internal static string Login(YamlValue value)
        => Text(value) is { Length: <= 40 } name && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ? name : throw Invalid("A login, organization or team name is invalid.");

    /// <summary>Reads a trimmed text of at most 256 characters.</summary>
    /// <exception cref="FormatException">The value is empty, padded or too long; the message is <paramref name="message"/>.</exception>
    internal static string Bounded(YamlValue value, string message) => Text(value) is { Length: <= 256 } text && text == text.Trim() ? text : throw Invalid(message);

    private static Uri Origin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && uri.AbsolutePath == "/" && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw Invalid("server must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.");

    private static FormatException Invalid(string message) => new(message);
}
