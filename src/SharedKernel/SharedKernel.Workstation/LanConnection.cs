using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Reads as the account the active NetworkManager connection of the link to the local network, and changes its routing rules as root.</summary>
/// <param name="declaration">The priority of the rule.</param>
/// <param name="prefix">The local network.</param>
/// <param name="device">The interface of the link.</param>
/// <param name="profile">The UUID of the connection.</param>
internal sealed class LanConnection(LanRouteDeclaration declaration, LanPrefix prefix, string device, string profile)
{
    /// <summary>The path of <c>nmcli</c>.</summary>
    public const string Program = "/usr/bin/nmcli";

    private const int NotRunning = 8;
    private const string Rules = "ipv4.routing-rules";

    // WHY: NetworkManager stores the main table by its number.
    private const string MainTable = "254";

    private readonly string _priority = declaration.Priority.ToString(CultureInfo.InvariantCulture);

    /// <summary>Gets the interface of the link.</summary>
    public string Device => device;

    /// <summary>Gets the UUID of the connection.</summary>
    public string Profile => profile;

    /// <summary>Finds the active connection of an interface.</summary>
    /// <param name="declaration">The priority of the rule.</param>
    /// <param name="prefix">The local network.</param>
    /// <param name="device">The interface, whose name was checked.</param>
    /// <param name="runner">Runs <c>nmcli</c> as the account.</param>
    /// <param name="note">Gets why there is no connection.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The connection, or <see langword="null"/> when NetworkManager does not manage the interface.</returns>
    /// <exception cref="InvalidOperationException">The connections cannot be read, or the interface has several.</exception>
    public static async Task<LanConnection?> Find(
        LanRouteDeclaration declaration, LanPrefix prefix, string device, IProcessRunner runner, Action<string> note, CancellationToken cancellationToken)
    {
        var output = await runner.Run(
            HostProgram.StartInfo(Program, "-t", "-f", "UUID,DEVICE", "connection", "show", "--active"), null, cancellationToken).ConfigureAwait(false);
        if (output.ExitCode == NotRunning)
        {
            note($"NetworkManager does not run, so nothing keeps the local network on the link of {device}.");
            return null;
        }

        if (output.ExitCode != 0)
        {
            throw prefix.Failed("nmcli connection show", output);
        }

        string[] profiles =
        [
            .. HostProgram.Lines(output.StandardOutput).Select(static line => line.Split(':'))
                .Where(fields => fields.Length == 2 && fields[1] == device).Select(static fields => fields[0]),
        ];
        if (profiles.Length == 0)
        {
            note($"NetworkManager has no active connection for {device}, so nothing keeps the local network on its link.");
            return null;
        }

        return profiles is [var profile] && Guid.TryParseExact(profile, "D", out _)
            ? new LanConnection(declaration, prefix, device, profile)
            : throw new InvalidOperationException($"NetworkManager printed no single connection for {device}.");
    }

    /// <summary>Reports whether the connection stores the rule.</summary>
    /// <param name="runner">Runs <c>nmcli</c> as the account.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The rules cannot be read, or the connection stores another rule with the priority.</exception>
    public async Task<bool> IsSaved(IProcessRunner runner, CancellationToken cancellationToken)
    {
        var stored = await prefix.Run(runner, "nmcli connection show", Program, ["-g", Rules, "connection", "show", "uuid", profile], cancellationToken).ConfigureAwait(false);
        string[][] own =
        [
            .. stored.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(static rule => rule.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .Where(HasPriority),
        ];
        return own.Length == 0 || (own is [["priority", _, "to", var to, "table", MainTable or "main"]] && to == prefix.Text)
            ? own.Length == 1
            : throw new InvalidOperationException(
                $"The connection of {device} stores another routing rule with the priority {_priority}, which was kept. Remove it, or declare another priority.");
    }

    /// <summary>Stores the rule in the connection.</summary>
    /// <param name="privileged">Runs <c>nmcli</c> as root.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="InvalidOperationException">NetworkManager refused the rule.</exception>
    public async Task Save(IProcessRunner privileged, CancellationToken cancellationToken) => await prefix.Run(
        privileged,
        "nmcli connection modify",
        Program,
        ["connection", "modify", "uuid", profile, "+" + Rules, $"priority {_priority} to {prefix.Text} table {MainTable}"],
        cancellationToken).ConfigureAwait(false);

    /// <summary>Puts the stored rules of the connection into the kernel without ending the connection.</summary>
    /// <param name="privileged">Runs <c>nmcli</c> as root.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="InvalidOperationException">NetworkManager refused it.</exception>
    public async Task Reapply(IProcessRunner privileged, CancellationToken cancellationToken) => await prefix.Run(
        privileged, "nmcli device reapply", Program, ["device", "reapply", device], cancellationToken).ConfigureAwait(false);

    private bool HasPriority(string[] rule)
    {
        var index = Array.IndexOf(rule, "priority");
        return index >= 0 && index + 1 < rule.Length && rule[index + 1] == _priority;
    }
}
