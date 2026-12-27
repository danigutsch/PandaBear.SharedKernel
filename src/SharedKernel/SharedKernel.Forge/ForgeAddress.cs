using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.Forge;

/// <summary>
/// Names one forge: its kind and the HTTPS address of its web interface. GitHub has one address,
/// <c>https://github.com</c>; every other address names a Forgejo instance.
/// </summary>
public sealed record ForgeAddress
{
    private const string GitHubName = "github";
    private const string GitHubHost = "github.com";

    private ForgeAddress(ForgeKind kind, Uri server)
    {
        Kind = kind;
        Server = server;
    }

    /// <summary>Gets GitHub, at <c>https://github.com/</c>.</summary>
    public static ForgeAddress GitHub { get; } = new(ForgeKind.GitHub, new Uri("https://github.com/"));

    /// <summary>Gets the kind of the forge.</summary>
    public ForgeKind Kind { get; }

    /// <summary>Gets the address of the web interface: absolute HTTPS without user information, a query, or a fragment.</summary>
    public Uri Server { get; }

    /// <summary>
    /// Reads <c>github</c>, in any case, or an address. An address is absolute HTTPS without user information, a query, or
    /// a fragment. The host <c>github.com</c>, with the default port and no path, is <see cref="GitHub"/>; with a port or
    /// a path it names nothing. Any other address is a Forgejo instance, whose path, such as that of an instance behind a
    /// sub-path, is kept.
    /// </summary>
    /// <param name="value">The name or the address, such as <c>github</c> or <c>https://codeberg.org</c>.</param>
    /// <param name="address">The forge, or <see langword="null"/> when the value names none.</param>
    /// <returns><see langword="true"/> when the value names a forge.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static bool TryParse(string value, [NotNullWhen(true)] out ForgeAddress? address)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (string.Equals(value, GitHubName, StringComparison.OrdinalIgnoreCase))
        {
            address = GitHub;
            return true;
        }

        address = Uri.TryCreate(value, UriKind.Absolute, out var server) ? FromServer(server) : null;
        return address is not null;
    }

    /// <summary>Reads an address as <see cref="TryParse"/> does.</summary>
    /// <param name="server">The address, such as <c>https://codeberg.org</c>.</param>
    /// <returns>The forge, or <see langword="null"/> when the address names none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="server"/> is <see langword="null"/>.</exception>
    public static ForgeAddress? FromServer(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (!server.IsAbsoluteUri
            || server.Scheme != Uri.UriSchemeHttps
            || server.UserInfo.Length > 0
            || server.Query.Length > 0
            || server.Fragment.Length > 0)
        {
            return null;
        }

        if (!string.Equals(server.Host, GitHubHost, StringComparison.OrdinalIgnoreCase))
        {
            return new ForgeAddress(ForgeKind.Forgejo, server);
        }

        return server.IsDefaultPort && server.AbsolutePath == "/" ? GitHub : null;
    }

    /// <summary>Returns <c>github</c> for GitHub and the address for any other forge: a value that <see cref="TryParse"/> reads.</summary>
    public override string ToString() => Kind == ForgeKind.GitHub ? GitHubName : Server.ToString();
}
