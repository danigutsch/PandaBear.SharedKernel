using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The people whose Authentik accounts the declaration manages, and the few settings that the lifecycle commands need.</summary>
/// <param name="Members">The declared people.</param>
/// <param name="AdminGroup">The group whose members must hold a confirmed second factor, or <see langword="null"/> when none is declared.</param>
/// <param name="DefaultPath">The directory path that a new account is created under.</param>
/// <param name="Handoff">Further numbered steps that a person reads after choosing a password; plain text and never a credential.</param>
/// <param name="Offboarding">The titles of the offboarding steps that belong to other services and stay with the operator.</param>
internal sealed partial record AuthentikPeopleDeclaration(IReadOnlyList<AuthentikPerson> Members, string? AdminGroup, string DefaultPath, IReadOnlyList<string> Handoff, IReadOnlyList<string> Offboarding)
{
    private const int MaxLength = 256;
    private const int MaxPeople = 1000;
    private const string PlaceholderMarker = "CHANGE_ME";

    /// <summary>Reads the <c>people</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous, unknown, or lists a person twice or with an invalid value.</exception>
    internal static AuthentikPeopleDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, ["members"], ["adminGroup", "defaultPath", "handoff", "offboarding"]);
        var members = Items(fields["members"]).Select(ReadPerson).ToArray();
        if (members.Length is 0 or > MaxPeople || members.Select(static person => person.Username).Distinct(StringComparer.Ordinal).Count() != members.Length)
        {
            throw new FormatException("people.members must list at least one person, each username once.");
        }

        var real = members.Select(static person => person.Email).Where(static email => !email.Contains(PlaceholderMarker, StringComparison.Ordinal)).Select(static email => email.ToUpperInvariant()).ToArray();
        if (real.Distinct(StringComparer.Ordinal).Count() != real.Length)
        {
            throw new FormatException("people.members lists an email address twice.");
        }

        var path = fields.TryGetValue("defaultPath", out var value) ? Line(value) : "users";
        return new(members, fields.TryGetValue("adminGroup", out var admin) ? Line(admin) : null, path, Lines(fields, "handoff"), Lines(fields, "offboarding"));
    }

    private static IReadOnlyList<string> Lines(Dictionary<string, YamlValue> fields, string key)
        => fields.TryGetValue(key, out var list) ? [.. Items(list).Select(Line)] : [];

    private static AuthentikPerson ReadPerson(YamlValue node)
    {
        var fields = Fields(node, "username", "displayName", "email", "groups");
        var username = Line(fields["username"]);
        var email = Line(fields["email"]);
        var groups = Items(fields["groups"]).Select(Line).ToArray();
        if (!Username().IsMatch(username) || !Email().IsMatch(email) || groups.Length == 0 || groups.Distinct(StringComparer.Ordinal).Count() != groups.Length)
        {
            throw new FormatException("A person needs a plain username, a real email address and a nonempty list of distinct groups.");
        }

        return new(username, Line(fields["displayName"]), email, [.. groups.Order(StringComparer.Ordinal)]);
    }

    private static string Line(YamlValue value) => Text(value) is { Length: <= MaxLength } text && text == text.Trim() ? text : throw new FormatException("A people value is invalid.");

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._@+-]{0,149}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Username();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Email();
}
