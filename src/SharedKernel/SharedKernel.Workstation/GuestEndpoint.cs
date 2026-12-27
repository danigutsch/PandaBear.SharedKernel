using System.Net;
using SharedKernel.Processes.OpenSsh;

namespace SharedKernel.Workstation;

/// <summary>Where the SSH server of the guest is, as the host itself knows it. Nothing that the guest says takes part.</summary>
/// <param name="guest">The guest, whose settings are valid.</param>
/// <param name="host">The host.</param>
internal sealed class GuestEndpoint(GuestVmDeclaration guest, WorkstationHost host)
{
    private const string Unsent = "No token was sent.";
    private const string Record = "Run workstation guest-vm apply to record it.";

    private readonly GuestAccessFiles _files = new(guest.Access, host.RequireHome());

    /// <summary>Gets the absolute directory in which the host keeps what it needs for the guest.</summary>
    public string AccessDirectory => Path.GetDirectoryName(_files.KeyPath)!;

    /// <summary>Returns the target. The address comes only from the bridge interface, and exactly one host key must be recorded for it.</summary>
    /// <exception cref="InvalidOperationException">
    /// The host key is not recorded, the host has no private key of its own, or the bridge does not have exactly one IPv4 address.
    /// </exception>
    /// <exception cref="IOException">The record cannot be read.</exception>
    public async Task<SshTarget> Target(CancellationToken cancellationToken)
    {
        var record = await HomeWrite.Observe(_files.Record, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"{_files.DisplayName} does not exist, so the SSH host key of the guest is unknown. {Unsent} {Record}");
        var address = Address();
        var port = guest.Guest.SshPort;
        var recorded = TemplateText.Decode(record.Content.Span);
        if (!recorded.StartsWith(GuestHostKey.Host(address, port) + " ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{_files.DisplayName} has no host key for {address}. {Unsent} {Record}");
        }

        if (!GuestHostKey.IsRecord(recorded, address, port))
        {
            throw new InvalidOperationException($"{_files.DisplayName} must have exactly one line, with an ed25519 key for {address}. {Unsent} {Record}");
        }

        return _files.HasPrivateKey()
            ? new SshTarget(IPAddress.Parse(address), port, guest.Guest.User, _files.RecordPath, _files.KeyPath)
            : throw new InvalidOperationException($"{_files.KeyDisplayName} does not exist. {Unsent}");
    }

    /// <summary>Checks that the guest accepts a connection.</summary>
    /// <exception cref="InvalidOperationException">The host does not allow the connection.</exception>
    /// <exception cref="TimeoutException">The guest does not answer.</exception>
    public async Task Probe(SshTarget target, CancellationToken cancellationToken)
    {
        try
        {
            await host.ProbeGuest(guest.Network.Bridge, target.Address.ToString(), target.Port, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new TimeoutException($"{exception.Message} {Unsent}", exception);
        }
    }

    private string Address()
    {
        var bridge = guest.Network.Bridge;
        return host.InterfaceAddresses(bridge) switch
        {
            [] => throw new InvalidOperationException($"The bridge {bridge} does not exist or has no IPv4 address. {Unsent}"),
            [var only] => GuestNetwork.Parse(only, guest.Network.GuestHostNumber).GuestAddress,
            _ => throw new InvalidOperationException($"The bridge {bridge} has more than one IPv4 address. {Unsent}"),
        };
    }
}
