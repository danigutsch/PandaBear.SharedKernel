using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Runs shell scripts on a machine through the SSH client of the account, which takes the address, the key, and the pinned host key from its own
/// configuration. It never asks a question and never accepts an unknown host key.
/// </summary>
/// <param name="name">The host as the SSH configuration names it.</param>
/// <param name="ssh">The absolute path of the SSH client.</param>
internal sealed class RemoteHost(string name, string ssh)
{
    private const int ConnectionFailed = 255;
    private const int MaxOutputBytes = 8 * 1024 * 1024;

    // WHY: The configuration of the account can reuse a connection with weaker checks, trust a key from DNS, or let the client leave before the script ends.
    private static readonly string[] Options =
    [
        "BatchMode=yes", "StrictHostKeyChecking=yes", "ClearAllForwardings=yes", "ForwardAgent=no", "ForwardX11=no", "PermitLocalCommand=no", "RemoteCommand=none",
        "ControlMaster=no", "ControlPath=none", "VerifyHostKeyDNS=no", "GSSAPIDelegateCredentials=no", "ForkAfterAuthentication=no", "StdinNull=no", "SessionType=default",
        "ConnectTimeout=15", "ServerAliveInterval=15", "ServerAliveCountMax=4",
    ];

    /// <summary>Gets the host as the SSH configuration names it.</summary>
    public string Name => name;

    /// <summary>Runs a script with the shell of the system.</summary>
    /// <param name="script">The script, which gets the arguments as <c>$1</c> and so on.</param>
    /// <param name="input">What the script reads from standard input.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The connection failed.</exception>
    public async Task<ProcessOutput> Run(string script, ReadOnlyMemory<byte> input, string[] arguments, CancellationToken cancellationToken)
    {
        var command = string.Join(' ', ["exec", "/bin/sh", "-c", Quote(script), "sh", .. arguments.Select(Quote)]);
        var startInfo = HostProgram.StartInfo(ssh, ["-T", .. Options.SelectMany(static option => (string[])["-o", option]), "--", name, command]);

        // WHY: The longest script downloads an SDK, whose own limit is 20 minutes.
        var output = await new BoundedProcessRunner(TimeSpan.FromMinutes(30))
            .Capture(startInfo, input, MaxOutputBytes, MaxOutputBytes, cancellationToken).ConfigureAwait(false);
        ProcessOutput text = new(output.ExitCode, Encoding.UTF8.GetString(output.StandardOutput.Span), output.StandardError);
        return text.ExitCode == ConnectionFailed ? throw HostProgram.Failed($"The SSH connection to {name}", text) : text;
    }

    private static string Quote(string value) => $"'{value.Replace("'", "'\\''", StringComparison.Ordinal)}'";
}
