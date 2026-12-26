using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Workstation;

/// <summary>One named Podman connection to the engine of another host, or of a WSL distribution, through SSH.</summary>
/// <param name="connection">The name of the connection: letters, digits, <c>.</c>, <c>_</c>, and <c>-</c>.</param>
/// <param name="user">The account of the engine.</param>
/// <param name="host">The host name or the literal address of the SSH server, without brackets.</param>
/// <param name="socketPath">The absolute path of the API socket on the host of the engine, such as <c>/run/user/1234/podman/podman.sock</c>.</param>
/// <param name="identityFile">
/// The private key that Podman offers, as an absolute path or one that starts with <c>~/</c>. It is only named, and never read.
/// </param>
/// <param name="port">The port of the SSH server.</param>
/// <param name="makeDefault">Whether Podman uses the connection without a selection.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class EngineClientDeclaration(
    string connection, string user, string host, string socketPath, string identityFile, int port = 22, bool makeDefault = false)
{
    private const int MaxNameLength = 64;
    private const int MaxHostLength = 253;
    private const string Punctuation = "._-";
    private const string HomePrefix = "~/";

    /// <summary>Gets the name of the connection.</summary>
    public string Connection { get; } = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>Gets the account of the engine.</summary>
    public string User { get; } = user ?? throw new ArgumentNullException(nameof(user));

    /// <summary>Gets the host name or the literal address of the SSH server.</summary>
    public string Host { get; } = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>Gets the path of the API socket on the host of the engine.</summary>
    public string SocketPath { get; } = socketPath ?? throw new ArgumentNullException(nameof(socketPath));

    /// <summary>Gets the path of the private key that Podman offers.</summary>
    public string IdentityFile { get; } = identityFile ?? throw new ArgumentNullException(nameof(identityFile));

    /// <summary>Gets the port of the SSH server.</summary>
    public int Port { get; } = port;

    /// <summary>Gets whether Podman uses the connection without a selection.</summary>
    public bool MakeDefault { get; } = makeDefault;

    /// <summary>Gets the address as Podman stores it, always with the port.</summary>
    internal string Address => string.Create(
        CultureInfo.InvariantCulture, $"ssh://{User}@{(Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]" : Host)}:{Port}{SocketPath}");

    /// <summary>Gets the SSH server as a known-hosts file names it: with brackets and the port, unless the port is 22.</summary>
    internal string KnownHostsName => Port == 22 ? Host : string.Create(CultureInfo.InvariantCulture, $"[{Host}]:{Port}");

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsName(Connection) => $"connection must be {NameRule}",
        _ when !IsName(User) => $"user must be {NameRule}",
        _ when !IsHost(Host) => "host must be a host name or a literal IPv4 or IPv6 address, without brackets, user, and port.",
        _ when Port is < 1 or > 65535 => "port must be 1 to 65535.",
        _ when !IsSocketPath(SocketPath) => "socketPath must be an absolute path of ASCII letters, digits, ., _, and - between single / separators, without . or .. segments.",
        _ when !IsIdentity(IdentityFile) => "identityFile must be an absolute path or start with ~/, without . or .. segments.",
        _ => null,
    };

    private static string NameRule => "a name of at most 64 ASCII letters, digits, ., _, and - that does not start with -.";

    /// <summary>Returns the absolute path of the private key.</summary>
    /// <param name="home">The home directory of the account.</param>
    internal string IdentityBelow(string home) =>
        IdentityFile.StartsWith(HomePrefix, StringComparison.Ordinal) ? Path.GetFullPath(Path.Join(home, IdentityFile[HomePrefix.Length..])) : IdentityFile;

    private static bool IsName(string value) => value.Length <= MaxNameLength && DeclarationRules.IsName(value, Punctuation);

    /// <summary>Reports whether a value is a host. A short form of an IPv4 address, such as <c>127.1</c>, is neither a name nor an address.</summary>
    private static bool IsHost(string value)
    {
        if (value.Contains(':', StringComparison.Ordinal))
        {
            return value.All(static character => char.IsAsciiHexDigit(character) || character is ':' or '.')
                && IPAddress.TryParse(value, out var address)
                && address.AddressFamily == AddressFamily.InterNetworkV6;
        }

        return value.All(static character => char.IsAsciiDigit(character) || character == '.')
            ? IPAddress.TryParse(value, out var literal) && literal.ToString() == value
            : value.Length <= MaxHostLength && value.Split('.').All(IsLabel);
    }

    private static bool IsLabel(string label) => label.Length is > 0 and <= 63 && DeclarationRules.IsName(label, "-") && label[^1] != '-';

    private static bool IsSocketPath(string value) =>
        value.StartsWith('/', StringComparison.Ordinal)
        && value[1..].Split('/').All(static segment => segment is not ("." or "..") && DeclarationRules.IsName(segment, Punctuation));

    private static bool IsIdentity(string value) => value.StartsWith(HomePrefix, StringComparison.Ordinal)
        ? DeclarationRules.IsRelativePath(value[HomePrefix.Length..])
        : DeclarationRules.IsAbsolutePath(value) && !value.Split('/', '\\').Any(static segment => segment is "." or "..");
}
