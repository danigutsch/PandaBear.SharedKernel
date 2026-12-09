using System.Net;
using System.Net.Sockets;
using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.InfrastructureInventory;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The scope of the recovery overrides on a secondary DNS server: the only names that may be overridden, the addresses they may point at, the
/// time to live and the comment that marks a record as owned by the recovery.
/// </summary>
/// <param name="Admin">Administration origin and credential reference of the secondary server.</param>
/// <param name="Ttl">The time to live, in seconds, of every override.</param>
/// <param name="Owner">The comment that marks an override as owned; a record with another comment is never overwritten.</param>
/// <param name="Targets">The address each target (<c>standby</c>, <c>primary</c>) points a name at.</param>
/// <param name="Names">The fully qualified name each service key may override; nothing else may be.</param>
internal sealed record DnsRecoveryDeclaration(TechnitiumAdmin Admin, int Ttl, string Owner, IReadOnlyDictionary<string, string> Targets, IReadOnlyDictionary<string, string> Names)
{
    /// <summary>The targets every declaration must define, and the only ones a command may select.</summary>
    internal static readonly string[] TargetNames = ["standby", "primary"];

    /// <summary>Reads and validates the whole declaration before any credential is resolved.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown, duplicated or malformed.</exception>
    internal static async Task<DnsRecoveryDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "endpoint", "admin", "ttl", "owner", "targets", "names"], [], ct).ConfigureAwait(false);
        var admin = Fields(root["admin"], "username", "passwordRef");
        var user = Text(admin["username"]);
        if (user != user.Trim() || user.Length > 255)
        {
            throw new FormatException("admin.username is invalid.");
        }

        var ttl = Count(root["ttl"], 86_400);
        var owner = Text(root["owner"]);
        if (ttl == 0 || owner != owner.Trim() || owner.Length > 128)
        {
            throw new FormatException("ttl must be 1 to 86400 and owner at most 128 characters without surrounding white space.");
        }

        var targets = Fields(root["targets"], TargetNames);
        var addresses = TargetNames.ToDictionary(static name => name, name => Address(targets[name]), StringComparer.Ordinal);
        return new(new(SmokeDeclaration.Origin(root["endpoint"]), user, SmokeDeclaration.Reference(admin["passwordRef"])), ttl, owner, addresses, ServiceNames(root["names"]));
    }

    private static Dictionary<string, string> ServiceNames(YamlValue node)
    {
        if (node.Kind != YamlValueKind.Mapping || node.Tag is not null || node.Anchor is not null || node.Entries.Count is 0 or > 16)
        {
            throw new FormatException("names must hold between one and sixteen services.");
        }

        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in node.Entries)
        {
            if (!names.TryAdd(SmokeDeclaration.Identifier(key, "A service key"), Name(Text(value))))
            {
                throw new FormatException("A service key is declared twice.");
            }
        }

        return names.Values.Distinct(StringComparer.Ordinal).Count() == names.Count ? names : throw new FormatException("Two services override the same name.");
    }

    private static string Address(YamlValue node)
        => IPAddress.TryParse(Text(node), out var address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == Text(node)
            ? Text(node) : throw new FormatException("A target must be an IPv4 address in canonical form.");

    private static string Name(string value)
    {
        var name = PrimaryDnsZone.CanonicalName(value);
        var labels = name.Split('.');
        return labels.Length >= 2 && name.Length <= 253 && labels.All(static label => label.Length is > 0 and <= 63 && label.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            ? name : throw new FormatException("A name must be a fully qualified DNS name.");
    }
}
