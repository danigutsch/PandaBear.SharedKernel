using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;
using SharedKernel.Processes.OpenSsh;

namespace SharedKernel.Workstation;

/// <summary>
/// Delivers a short-lived token into the guest, from <see cref="Create"/>. The token goes only to the recorded host key, over a
/// connection that is bound to the bridge. It is never in an argument, a message, or a file of the host.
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

    /// <summary>
    /// Checks everything that a delivery needs, so that no token is created in vain: the recorded host key, the private key, the programs, and
    /// that the guest accepts a connection.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <exception cref="InvalidOperationException">The host cannot send a token to the guest.</exception>
    /// <exception cref="IOException">The record cannot be read.</exception>
    /// <exception cref="TimeoutException">The guest does not answer.</exception>
    public async Task Check(CancellationToken cancellationToken)
    {
        using var ssh = await Open(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Delivers the token on the standard input of a program in the guest, so the host keeps no file with it. A program in the guest that reads the
    /// file sees the previous token or the new one, never a part of one.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <exception cref="ArgumentException"><paramref name="token"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="InvalidOperationException">The guest refused the token, or <see cref="Check"/> fails.</exception>
    /// <exception cref="IOException">The record cannot be read.</exception>
    /// <exception cref="TimeoutException">The guest does not answer.</exception>
    public async Task Deliver(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var content = Encoding.UTF8.GetBytes(token);
        try
        {
            using var ssh = await Open(cancellationToken).ConfigureAwait(false);
            await Send(ssh.CreateCommand(Receive(content.Length)), content, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>
    /// Returns the program that takes the token in the guest. It writes a new file that only the account of the guest can read, and renames it over the
    /// old one when the whole token arrived. Standard input also ends when the connection breaks.
    /// </summary>
    private ProcessStartInfo Receive(int length)
    {
        const string Script = """set -eu; umask 077; set -C; draft=$1.$2; : > "$draft"; trap 'rm -f -- "$draft"' EXIT; trap 'exit 1' HUP INT TERM; cat >> "$draft"; [ "$(wc -c < "$draft")" -eq "$3" ] || { echo 'only a part of the token arrived' >&2; exit 1; }; mv -f -T -- "$draft" "$1" """;
        return new ProcessStartInfo("/bin/sh", ["-c", Script.TrimEnd(), "sh", _token.GuestFile, $"{Guid.NewGuid():N}", length.ToString(CultureInfo.InvariantCulture)]);
    }

    /// <summary>Opens the transport after every check that needs no guest, and checks that the guest accepts a connection.</summary>
    private async Task<PinnedSshRunner> Open(CancellationToken cancellationToken)
    {
        var target = await _endpoint.Target(cancellationToken).ConfigureAwait(false);
        var ssh = await Transport(target, cancellationToken).ConfigureAwait(false);
        try
        {
            // WHY: This finds the program of SSH, and an argument that cannot reach the guest.
            _ = ssh.CreateCommand(Receive(0));
            await _endpoint.Probe(target, cancellationToken).ConfigureAwait(false);
            return ssh;
        }
        catch
        {
            ssh.Dispose();
            throw;
        }
    }

    private async Task<PinnedSshRunner> Transport(SshTarget target, CancellationToken cancellationToken)
    {
        GuestPrograms programs = new(_host.Observer, new ElevationRequiredRunner("guest-vm"), _host.SystemRoot);
        try
        {
            var opened = await PinnedSshRunner.Open(target, new GuestProgramResolver(programs), _host.Observer, useSudo: false, _connect, cancellationToken).ConfigureAwait(false);
            return opened.TryGetError(out var error) ? throw new InvalidOperationException($"No token was sent. {error.Detail}") : opened.Value;
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                "The command line of this tool cannot be the proxy command of SSH. No token was sent. Install the tool at a path without control characters and backslashes.", exception);
        }
    }

    private async Task Send(ProcessStartInfo client, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        // WHY: OpenSSH ends with this code for its own failures, and the program in the guest never does.
        const int NoSession = 255;
        ProcessOutput output;
        try
        {
            output = await _host.SendInput(client, content, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            throw new TimeoutException("The connection to the guest ended before the token was sent.", exception);
        }

        var cause = UntrustedText.Shown(output.StandardError);
        if (output.ExitCode == NoSession && !IsRefused(output.StandardError))
        {
            throw new TimeoutException($"The guest did not answer over SSH: {cause}");
        }

        if (output.ExitCode != 0)
        {
            throw new InvalidOperationException($"The guest did not take the token: {cause}");
        }
    }

    /// <summary>Reports whether the two sides did not accept each other, which a later attempt meets again.</summary>
    private static bool IsRefused(string error) =>
        error.Contains("Host key verification failed", StringComparison.Ordinal) || error.Contains("Permission denied", StringComparison.Ordinal);
}
