namespace SharedKernel.Sandbox.Containers;

/// <summary>
/// A proxy on the loopback of this machine for one container that has no network of its own. It only opens tunnels (<c>CONNECT</c>) to
/// port 443 of the hosts on its list, and only to public addresses. Everything else is refused and kept as a <see cref="SandboxDenial"/>.
/// A restore command of <see cref="PodmanSandbox"/> gets such a proxy by itself; this type is for a container that another package starts.
/// </summary>
public sealed class HostListProxy : IAsyncDisposable
{
    private readonly RestoreProxy _proxy;

    private HostListProxy(RestoreProxy proxy) => _proxy = proxy;

    /// <summary>Gets the port on the loopback of this machine.</summary>
    public int Port => _proxy.Port;

    /// <summary>Gets what was refused so far, each target and reason once.</summary>
    public IReadOnlyList<SandboxDenial> Denials => _proxy.Denials;

    /// <summary>
    /// Gets the value of the <c>--network</c> option of <c>podman run</c> for the container: it has no interface but its loopback, and one
    /// port of that leads to this proxy. So no name resolves and no address is reachable, except through the proxy.
    /// </summary>
    public string PodmanNetwork => PodmanArguments.ProxyNetwork(Port);

    /// <summary>Gets the environment variables that lead the programs in the container to this proxy.</summary>
    public IReadOnlyDictionary<string, string> Variables => PodmanArguments.VariablesOfProxy(Port);

    /// <summary>Starts a proxy for a list of hosts. Dispose it when the container has ended.</summary>
    /// <param name="hosts">The hosts that the container may reach, as DNS names.</param>
    /// <returns>The proxy, which listens already.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hosts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A host is not a DNS name. See <see cref="IsHostName"/>.</exception>
    public static HostListProxy Start(IReadOnlyCollection<string> hosts) => Start(hosts, RestoreUpstream.Network);

    /// <summary>Returns whether a text can be on the list: a DNS name such as <c>api.example.org</c>, not an address, and without a port or a wildcard.</summary>
    /// <param name="host">The text.</param>
    /// <returns><see langword="true"/> when it is such a name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
    public static bool IsHostName(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return PodmanArguments.IsHostName(host);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _proxy.DisposeAsync().ConfigureAwait(false);

    /// <summary>Starts a proxy that reaches the hosts in the given way. Tests replace the network of this machine.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="hosts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A host is not a DNS name.</exception>
    internal static HostListProxy Start(IReadOnlyCollection<string> hosts, RestoreUpstream upstream)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        PodmanArguments.CheckHosts(hosts, nameof(hosts));
        return new HostListProxy(RestoreProxy.Start(hosts, upstream));
    }
}
