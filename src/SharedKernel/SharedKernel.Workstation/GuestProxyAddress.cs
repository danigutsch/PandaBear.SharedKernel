using System.Globalization;
using System.Net;

namespace SharedKernel.Workstation;

/// <summary>Finds another program at the address and port of the proxy, which the rules of the host open to the guest.</summary>
/// <param name="run">What the steps share.</param>
internal sealed class GuestProxyAddress(GuestRun run)
{
    /// <summary>The service that the package of squid starts, and that the step of the proxy stops.</summary>
    public const string DefaultUnit = "squid.service";

    /// <summary>Checks the address with the state of the host, before a rule opens it.</summary>
    /// <param name="network">The addresses, or <see langword="null"/> without a bridge.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Whether the listener can belong to the proxy or to the default service, for a check right before the change.</returns>
    /// <exception cref="InvalidOperationException">Another program listens there.</exception>
    public async Task<bool> Check(GuestNetwork? network, CancellationToken cancellationToken)
    {
        var programs = run.Programs.Files;
        GuestProxyFiles proxy = new(run.Declaration.Name);
        var other = await programs.State(DefaultUnit, cancellationToken).ConfigureAwait(false);
        var mayListen = other.IsRunning
            || (network is not null
                && !OperatingSystem.IsWindows()
                && IsOwn(
                    network,
                    await programs.State(proxy.Unit, cancellationToken).ConfigureAwait(false),
                    await InstalledFile.ReadSystem(Path.Join(run.Programs.SystemRoot, proxy.ConfigurationPath), cancellationToken).ConfigureAwait(false)));
        RequireFree(network, mayListen);
        return mayListen;
    }

    /// <summary>Reports whether the unit of the proxy runs with the address and the port.</summary>
    /// <param name="network">The addresses.</param>
    /// <param name="state">The state of the unit.</param>
    /// <param name="configuration">The installed configuration, or <see langword="null"/>.</param>
    public bool IsOwn(GuestNetwork network, SshUnitState state, InstalledFile? configuration) =>
        state.IsRunning && configuration is not null
        && HostProgram.Lines(TemplateText.Decode(configuration.Content.Span)).Contains(GuestProxyFiles.Listener(network, run.Declaration.Proxy.Port));

    /// <summary>Checks that no other program listens where the proxy will, because its unit would then fail again and again, and the guest would reach that program.</summary>
    /// <param name="network">The addresses, or <see langword="null"/> without a bridge, when only a listener on every address can be in the way.</param>
    /// <param name="mayListen">Whether the listener can belong to the proxy, or to the default service that the step of the proxy stops first.</param>
    /// <exception cref="InvalidOperationException">Another program listens there.</exception>
    public void RequireFree(GuestNetwork? network, bool mayListen)
    {
        var port = run.Declaration.Proxy.Port;
        if (mayListen || run.Listeners().FirstOrDefault(listener => listener.Port == port && Covers(Plain(listener.Address), network)) is not { } found)
        {
            return;
        }

        var needed = network is null ? string.Create(CultureInfo.InvariantCulture, $"port {port} of the bridge") : string.Create(CultureInfo.InvariantCulture, $"{network.HostAddress}:{port}");
        throw new InvalidOperationException(
            $"Another program listens on {new IPEndPoint(Plain(found.Address), port)}, and the proxy of the guest needs {needed}. Stop that listener, and run the command again.");
    }

    // WHY: The host does not tell whether a listener on every IPv6 address also takes IPv4, which is the default of the kernel, so it counts.
    private static bool Covers(IPAddress address, GuestNetwork? network) =>
        address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) || address.ToString() == network?.HostAddress;

    private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
