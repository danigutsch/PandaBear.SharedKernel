using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs the programs of the SSH listener. A command of root runs to its end or its time limit; a cancellation takes effect before the next one,
/// because the account may not be able to stop it.
/// </summary>
/// <param name="observer">Runs the programs that only read, as the account.</param>
/// <param name="privileged">Runs the programs that change the host with administrator rights.</param>
/// <param name="limit">How long one of the latter may run.</param>
internal sealed class SshListenerPrograms(IProcessRunner observer, IProcessRunner privileged, TimeSpan limit)
{
    /// <summary>The unit that listens.</summary>
    public const string Socket = "ssh.socket";

    /// <summary>The unit that serves the connections.</summary>
    public const string Service = "ssh.service";

    /// <summary>The server.</summary>
    public const string Server = "/usr/sbin/sshd";

    /// <summary>How long a command of root may run. systemd itself gives a unit 90 seconds to stop.</summary>
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(2);

    private const string Systemctl = "/usr/bin/systemctl";
    private const string Install = "/usr/bin/install";

    /// <summary>Gets how long one of the programs that change the host may run.</summary>
    public TimeSpan Limit => limit;

    /// <summary>Returns the same programs with another time limit.</summary>
    public SshListenerPrograms Within(TimeSpan other) => new(observer, privileged, other);

    /// <summary>Reads what systemd reports about a unit.</summary>
    /// <exception cref="InvalidOperationException">systemd cannot be asked.</exception>
    public async Task<SshUnitState> State(string unit, CancellationToken cancellationToken)
    {
        var output = await observer.Run(HostProgram.StartInfo(Systemctl, "show", SshUnitState.Properties, unit), null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 || output.StandardOutput.Contains("LoadState=not-found", StringComparison.Ordinal)
            ? SshUnitState.Parse(unit, output.StandardOutput)
            : throw HostProgram.Failed($"systemctl show {unit}", output);
    }

    /// <summary>Copies a file with permissions, and creates the directories on the way.</summary>
    public async Task Copy(string source, string target, UnixFileMode mode, CancellationToken cancellationToken) =>
        await Run([Install, "-D", "-m", "0" + Convert.ToString((int)mode, 8), "--", source, target], cancellationToken).ConfigureAwait(false);

    /// <summary>Removes a file.</summary>
    public async Task Remove(string path, CancellationToken cancellationToken) =>
        await Run(["/usr/bin/rm", "-f", "--", path], cancellationToken).ConfigureAwait(false);

    /// <summary>Checks the settings of the server.</summary>
    /// <param name="file">The file to check in the place of the main settings, or <see langword="null"/> for all that the server reads.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task Check(string? file, CancellationToken cancellationToken)
    {
        // WHY: sshd refuses to check its settings without the directory that its unit otherwise creates.
        await Run([Install, "-d", "-m", "0755", "--", "/run/sshd"], cancellationToken).ConfigureAwait(false);
        await Run(file is null ? [Server, "-t"] : [Server, "-t", "-f", file], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Changes units of systemd.</summary>
    public async Task Units(string[] arguments, CancellationToken cancellationToken) =>
        await Run([Systemctl, .. arguments], cancellationToken).ConfigureAwait(false);

    /// <summary>Runs one program as root.</summary>
    /// <param name="command">The absolute path of the program and its arguments.</param>
    /// <param name="cancellationToken">Cancels the run before it starts.</param>
    /// <exception cref="InvalidOperationException">The program failed.</exception>
    /// <exception cref="TimeoutException">The program exceeded the limit.</exception>
    public async Task Run(string[] command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var action = $"{Path.GetFileName(command[0])} {string.Join(' ', command[1..])}";
        using CancellationTokenSource timeout = new(limit);
        try
        {
            _ = await HostProgram.Output(privileged, HostProgram.StartInfo(command[0], command[1..]), action, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, $"{action} did not finish within {limit.TotalSeconds} seconds."), exception);
        }
    }
}
