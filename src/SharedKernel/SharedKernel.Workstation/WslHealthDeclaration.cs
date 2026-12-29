using System.Net;

namespace SharedKernel.Workstation;

/// <summary>The resources that a WSL distribution should have, and where a health check reports that it does not.</summary>
/// <param name="processors">Optional. The exact number of processors.</param>
/// <param name="minMemoryKiB">Optional. The least memory, as <c>MemTotal</c> of <c>/proc/meminfo</c>.</param>
/// <param name="maxMemoryKiB">Optional. The most memory.</param>
/// <param name="notifyAddress">
/// Optional. The HTTPS address that gets the problems as text, without user information, query, or fragment. A <see cref="NotificationRecipient"/>
/// can have a confidential address instead.
/// </param>
/// <param name="notifyUser">Optional. The user name that a password is for.</param>
public sealed class WslHealthDeclaration(
    int? processors = null, long? minMemoryKiB = null, long? maxMemoryKiB = null, string? notifyAddress = null, string? notifyUser = null)
{
    /// <summary>What a user name must be.</summary>
    internal const string UserRule = "must have only ASCII letters, digits, ., _, -, and @, and not start with -.";

    private const int MaxUrlLength = 2048;

    /// <summary>The unspecified, loopback, private, shared, and link-local ranges.</summary>
    private static readonly IPNetwork[] LocalNetworks =
    [
        IPNetwork.Parse("0.0.0.0/8"), IPNetwork.Parse("127.0.0.0/8"), IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"), IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("::/96"), IPNetwork.Parse("fc00::/7"), IPNetwork.Parse("fe80::/10"), IPNetwork.Parse("fec0::/10"),

        // WHY: NAT64 and 6to4 addresses contain an IPv4 address, which can be a private one.
        IPNetwork.Parse("64:ff9b::/96"), IPNetwork.Parse("64:ff9b:1::/48"), IPNetwork.Parse("2002::/16"),
    ];

    /// <summary>The names that only a local network or this host resolves.</summary>
    private static readonly string[] LocalNames = ["localhost", "internal", "local", "home.arpa"];

    /// <summary>Gets the exact number of processors, or <see langword="null"/>.</summary>
    public int? Processors { get; } = processors;

    /// <summary>Gets the least memory in KiB, or <see langword="null"/>.</summary>
    public long? MinMemoryKiB { get; } = minMemoryKiB;

    /// <summary>Gets the most memory in KiB, or <see langword="null"/>.</summary>
    public long? MaxMemoryKiB { get; } = maxMemoryKiB;

    /// <summary>Gets the HTTPS address that gets the problems, or <see langword="null"/>.</summary>
    public string? NotifyAddress { get; } = notifyAddress;

    /// <summary>Gets the user name for the address, or <see langword="null"/>.</summary>
    public string? NotifyUser { get; } = notifyUser;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Processors is <= 0 => "processors must be positive.",
        _ when MinMemoryKiB is <= 0 => "minMemoryKiB must be positive.",
        _ when MaxMemoryKiB is <= 0 || MaxMemoryKiB < MinMemoryKiB => "maxMemoryKiB must be positive and at least minMemoryKiB.",
        _ when NotifyAddress is not null && AddressProblem(NotifyAddress) is { } problem => $"notifyAddress {problem}",
        _ when NotifyUser is not null && !IsUser(NotifyUser) => $"notifyUser {UserRule}",
        _ => null,
    };

    /// <summary>Returns why a value is no address for a notification, without quoting it, or <see langword="null"/>.</summary>
    internal static string? AddressProblem(string value) =>
        !IsPlainAddress(value) ? "must be an https address of at most 2048 characters without user information, query, fragment, and spaces."
        : IsLocal(new Uri(value)) ? "must not name this host, a local name, or an address of a private, link-local, loopback, or translated range."
        : null;

    /// <summary>Reports whether a value is a user name. Basic authentication ends the name at the first colon, so another part would become the password.</summary>
    internal static bool IsUser(string value) => DeclarationRules.IsName(value, "._-@");

    /// <summary>Reports whether the host is this one, a local name, or a literal address of a range that is not public. A name is not resolved.</summary>
    private static bool IsLocal(Uri address)
    {
        var host = address.IdnHost.TrimEnd('.');
        if (!IPAddress.TryParse(host, out var literal))
        {
            return !host.Contains('.', StringComparison.Ordinal)
                || LocalNames.Any(name => $".{host}".EndsWith($".{name}", StringComparison.OrdinalIgnoreCase));
        }

        literal = literal.IsIPv4MappedToIPv6 ? literal.MapToIPv4() : literal;
        return LocalNetworks.Any(network => network.Contains(literal));
    }

    private static bool IsPlainAddress(string value) =>
        value.Length <= MaxUrlLength
        && !value.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character) || character == '\\')
        && Uri.TryCreate(value, UriKind.Absolute, out var address)
        && address.Scheme == Uri.UriSchemeHttps
        && address is { UserInfo: "", Query: "", Fragment: "" }
        && !value.Contains('?', StringComparison.Ordinal)
        && !value.Contains('#', StringComparison.Ordinal);
}
