using System.Diagnostics;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Processes.OpenSsh;

namespace SharedKernel.Workstation;

/// <summary>
/// Delivers a short-lived token into the guest, from <see cref="Create"/>. The token goes only to the recorded host key, over a
/// connection that is bound to the bridge. It is never in an argument or a message, and it leaves no file on the host.
/// </summary>
public sealed class GuestTokenDelivery
{
    private readonly GuestTokenSettings _token;
    private readonly WorkstationHost _host;
    private readonly IReadOnlyList<string> _connect;
    private readonly GuestEndpoint _endpoint;

    private GuestTokenDelivery(GuestTokenSettings token, WorkstationHost host, IReadOnlyList<string> connect, GuestEndpoint endpoint)
    {
        _token = token;
        _host = host;
        _connect = connect;
        _endpoint = endpoint;
    }

    /// <summary>Gets the names of the repositories that the token must be limited to, at least one.</summary>
    public IReadOnlyList<string> Repositories => _token.Repositories;

    /// <summary>Gets the permissions that the token must be limited to.</summary>
    public IReadOnlyDictionary<string, string> Permissions => _token.Permissions;

    /// <summary>Gets the absolute directory in which the host keeps what it needs for the guest.</summary>
    public string AccessDirectory => _endpoint.AccessDirectory;

    /// <summary>Creates the delivery. It never uses <c>sudo</c>.</summary>
    /// <param name="configuration">The configuration. It must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, which nothing here checks.</param>
    /// <param name="host">The host.</param>
    /// <param name="connect">
    /// The command line that relays standard input and output through <see cref="GuestConnection"/>, up to the device: the absolute path of a program
    /// and its first arguments. The device, the address, and the port follow.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The configuration has no <c>guestVm</c> section, or the section has no <c>token</c>, or there is no home directory.</exception>
    public static GuestTokenDelivery Create(WorkstationConfiguration configuration, WorkstationHost host, IReadOnlyList<string> connect)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(connect);
        var guest = WorkstationSteps.Required(configuration.GuestVm, "guestVm");
        var token = WorkstationSteps.Required(guest.Token, "guestVm.token");
        return new GuestTokenDelivery(token, host, [.. connect, guest.Network.Bridge], new GuestEndpoint(guest, host));
    }

    /// <summary>Checks that the guest can get a token, so that none is created in vain.</summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">The host key of the guest is not recorded, or the bridge does not have exactly one IPv4 address.</exception>
    /// <exception cref="IOException">The record cannot be read.</exception>
    /// <exception cref="TimeoutException">The guest does not answer.</exception>
    public async Task Check(CancellationToken cancellationToken) => _ = await _endpoint.Target(cancellationToken).ConfigureAwait(false);

    /// <summary>Delivers the token. A program in the guest that reads the file sees the previous token or the new one, never a part of one.</summary>
    /// <param name="token">The token.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <exception cref="ArgumentException"><paramref name="token"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="InvalidOperationException">The guest refused the token, or <see cref="Check"/> fails.</exception>
    /// <exception cref="IOException">The token cannot be staged, or the record cannot be read.</exception>
    /// <exception cref="PlatformNotSupportedException">The host does not run Linux.</exception>
    /// <exception cref="TimeoutException">The guest does not answer.</exception>
    public async Task Deliver(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The delivery of a token needs Linux.");
        }

        var target = await _endpoint.Target(cancellationToken).ConfigureAwait(false);
        GuestPrograms programs = new(_host.Observer, new ElevationRequiredRunner("guest-vm"), _host.SystemRoot);
        var opened = await PinnedSshRunner.Open(
            target, new GuestProgramResolver(programs), _host.Observer, useSudo: false, _connect, cancellationToken).ConfigureAwait(false);
        if (opened.TryGetError(out var error))
        {
            throw new InvalidOperationException($"The token was not sent. {error.Detail}");
        }

        using var ssh = opened.Value;
        var staging = Path.Join(StagingDirectory.Require(_host.RuntimeDirectory), $"workstation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging, HomeFileModes.OwnerOnlyDirectory);
        try
        {
            var file = Path.Join(staging, "token");
            SecureFile.TryCreate(file, Encoding.UTF8.GetBytes(token), cancellationToken);
            await Send(ssh, file, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    private async Task Send(PinnedSshRunner ssh, string file, CancellationToken cancellationToken)
    {
        // WHY: scp writes into the file that it is given, so another name keeps a reader from a part of the token until the rename.
        var draft = $"{_token.GuestFile}.{Guid.NewGuid():N}";
        try
        {
            Require("copy the token into the guest", await ssh.Upload(file, draft, cancellationToken).ConfigureAwait(false));
            Require("replace the token in the guest", await InGuest("/usr/bin/mv", "--force", "--no-target-directory", "--", draft, _token.GuestFile).ConfigureAwait(false));
        }
        catch
        {
            await Remove().ConfigureAwait(false);
            throw;
        }

        async Task<ProcessOutput> InGuest(params string[] command) =>
            await ssh.Run(new ProcessStartInfo(command[0], command[1..]), null, cancellationToken).ConfigureAwait(false);

        async Task Remove()
        {
            try
            {
                await ssh.Run(new ProcessStartInfo("/usr/bin/rm", ["-f", "--", draft]), null, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (StepGuard.IsHostFailure(exception))
            {
                // WHY: The caller needs to know why the delivery failed, and the file stays readable only for the account in the guest.
            }
        }
    }

    private static void Require(string action, ProcessOutput output)
    {
        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException($"Cannot {action}: {UntrustedText.Shown(output.StandardError)}");
        }
    }
}
