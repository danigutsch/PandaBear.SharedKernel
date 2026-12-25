using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Connects the declared snap plugs.</summary>
/// <param name="connections">The declared connections.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="privileged">Runs programs through <c>sudo</c>.</param>
internal sealed class SnapConnectionSetup(IReadOnlyList<SnapConnection> connections, IProcessRunner observer, IProcessRunner privileged)
{
    private const string Snap = "snap";
    private const string Header = "Interface Plug Slot Notes";

    /// <summary>Lists the plugs that are not connected. A plug of a snap that is not installed is not connected.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (connections.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        if (!await SystemProgram.Exists(observer, Snap, cancellationToken).ConfigureAwait(false))
        {
            return new SetupObservation([.. connections.Select(Connect)], []);
        }

        var listed = await AptBootstrap.Command(observer, Snap, ["connections"], cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return SetupObservation.Unknown(listed.ErrorDetails!.Detail);
        }

        // WHY: snap prints nothing at all when no plug is connected.
        string[][] rows = [.. listed.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))];
        return rows.Length > 0 && string.Join(' ', rows[0]) != Header
            ? SetupObservation.Unknown("snap printed a connection table in a format that is not supported.")
            : new SetupObservation([.. connections.Where(connection => !rows.Skip(1).Any(row => IsConnected(connection, row))).Select(Connect)], []);
    }

    private static bool IsConnected(SnapConnection connection, string[] row) =>
        row is [_, var plug, var slot, ..] && plug == connection.PlugReference && slot != "-" && (connection.Slot is null || slot == connection.Slot);

    private SetupStep Connect(SnapConnection connection)
    {
        string[] ends = connection.Slot is null ? [connection.PlugReference] : [connection.PlugReference, connection.Slot];
        return new SetupStep(
            $"connect {string.Join(" to ", ends)}",
            PackageChangePrivilege.Elevated,
            async token =>
            {
                if (!await SystemProgram.Exists(observer, Snap, token).ConfigureAwait(false))
                {
                    return Result.Unavailable("/usr/bin/snap is not installed.");
                }

                var connected = await AptBootstrap.Command(privileged, Snap, ["connect", .. ends], token).ConfigureAwait(false);
                return connected.ToResult();
            });
    }
}
