using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Reads as the account the active NetworkManager connection of the link to the local network, and changes its routing rules as root.</summary>
/// <param name="declaration">The priority of the rule.</param>
/// <param name="prefix">The local network.</param>
/// <param name="device">The interface of the link.</param>
/// <param name="profile">The UUID of the connection.</param>
internal sealed partial class LanConnection(LanRouteDeclaration declaration, LanPrefix prefix, string device, string profile)
{
    /// <summary>The path of <c>nmcli</c>.</summary>
    public const string Program = "/usr/bin/nmcli";

    private const int NotRunning = 8;
    private const string Rules = "ipv4.routing-rules";

    private const string Limit = "suppress_prefixlength";

    // WHY: NetworkManager stores the main table by its number.
    private const string MainTable = "table 254";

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

        // WHY: The parser also takes signs and white space, and the text becomes an argument of a root command.
        return profiles is [var profile] && Guid.TryParseExact(profile, "D", out var id) && id.ToString("D") == profile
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
        if (own.Length == 0)
        {
            return false;
        }

        // WHY: NetworkManager prints the limit before the table, and older versions print it after the table.
        var end = own is [["priority", _, "to", var to, .. var rest]] && to == prefix.Text ? string.Join(' ', rest) : string.Empty;
        return end == $"{Limit} {prefix.Suppressed} {MainTable}" || end == $"{MainTable} {Limit} {prefix.Suppressed}"
            ? true
            : throw new InvalidOperationException(MainTableRule().IsMatch(end)
                ? $"The connection of {device} stores {AnotherLimit(declaration)}Remove it with {Removal(declaration, end, profile, device)}, and run the command again."
                : $"The connection of {device} stores another routing rule with the priority {_priority}, which was kept. Remove it, or declare another priority.");
    }

    /// <summary>Creates the error for a rule of the kernel with another limit or none, whose connection is not known.</summary>
    /// <param name="declaration">The priority of the rule.</param>
    /// <param name="limit">The limit of the rule, or <see langword="null"/>.</param>
    public static InvalidOperationException ActiveWithAnotherLimit(LanRouteDeclaration declaration, int? limit) => new(
        $"The host has {AnotherLimit(declaration)}Find its connection with nmcli -g {Rules} connection show uuid <uuid>, remove it with "
        + $"{Removal(declaration, limit is null ? MainTable : $"{MainTable} {Limit} {limit}", "<uuid>", "<interface>")}, and run the command again.");

    /// <summary>Stores the rule in the connection.</summary>
    /// <param name="privileged">Runs <c>nmcli</c> as root.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="InvalidOperationException">NetworkManager refused the rule.</exception>
    public async Task Save(IProcessRunner privileged, CancellationToken cancellationToken) => await prefix.Run(
        privileged,
        "nmcli connection modify",
        Program,
        ["connection", "modify", "uuid", profile, "+" + Rules, $"priority {_priority} to {prefix.Text} {MainTable} {Limit} {prefix.Suppressed}"],
        cancellationToken).ConfigureAwait(false);

    /// <summary>Puts the stored rules of the connection into the kernel without ending the connection.</summary>
    /// <param name="privileged">Runs <c>nmcli</c> as root.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <exception cref="InvalidOperationException">NetworkManager refused it.</exception>
    public async Task Reapply(IProcessRunner privileged, CancellationToken cancellationToken) => await prefix.Run(
        privileged, "nmcli device reapply", Program, ["device", "reapply", device], cancellationToken).ConfigureAwait(false);

    private static string AnotherLimit(LanRouteDeclaration declaration) =>
        $"the routing rule with the priority {declaration.Priority} without the {Limit} that the command sets, so it can send the traffic for the prefix to the gateway of another network. ";

    private static string Removal(LanRouteDeclaration declaration, string end, string profile, string device) =>
        $"sudo nmcli connection modify uuid {profile} -{Rules} \"priority {declaration.Priority} to <prefix> {end}\" and sudo nmcli device reapply {device}";

    [GeneratedRegex(@"\A(?:suppress_prefixlength [0-9]{1,3} )?table 254(?: suppress_prefixlength [0-9]{1,3})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex MainTableRule();

    private bool HasPriority(string[] rule)
    {
        var index = Array.IndexOf(rule, "priority");
        return index >= 0 && index + 1 < rule.Length && rule[index + 1] == _priority;
    }
}
