using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The variables that the cloud-init data of every guest can use.</summary>
internal static class GuestVariables
{
    private const string SshKey = "sshKey";
    private const string ProxyUrl = "proxyUrl";
    private const string AllowedDomains = "allowedDomainsJson";
    private const string User = "guestUser";
    private const string Mount = "persistentMount";

    /// <summary>Gets the names of the variables.</summary>
    public static IReadOnlyList<string> Names { get; } = [SshKey, ProxyUrl, AllowedDomains, User, Mount];

    /// <summary>Returns the values of the variables.</summary>
    /// <param name="declaration">The guest.</param>
    /// <param name="domains">The allowed domains, which hold no character that JSON escapes.</param>
    /// <param name="network">The addresses.</param>
    /// <param name="publicKey">The public key of the host.</param>
    public static Dictionary<string, string> Values(GuestVmDeclaration declaration, IReadOnlyList<string> domains, GuestNetwork network, string publicKey) =>
        new(StringComparer.Ordinal)
        {
            [SshKey] = publicKey,
            [ProxyUrl] = string.Create(CultureInfo.InvariantCulture, $"http://{network.HostAddress}:{declaration.Proxy.Port}"),
            [AllowedDomains] = $"[{string.Join(',', domains.Select(static domain => $"\"{domain}\""))}]",
            [User] = declaration.Guest.User,
            [Mount] = declaration.Storage.PersistentMount,
        };
}
