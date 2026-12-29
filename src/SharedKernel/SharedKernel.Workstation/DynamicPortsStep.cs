using System.Globalization;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Sets the dynamic TCP port range of Windows for IPv4 and IPv6. WinNAT reserves blocks of ports in it at each start, so a range over the fixed port
/// of a server can keep that server from listening.
/// </summary>
internal sealed class DynamicPortsStep : IConvergenceStep
{
    private const string Persistent = "persistent";

    private static readonly string[] Families = ["ipv4", "ipv6"];

    private readonly DynamicPortsDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The range.</param>
    /// <param name="runner">Runs <c>netsh</c>. An apply needs an elevated process.</param>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public DynamicPortsStep(DynamicPortsDeclaration declaration, IProcessRunner runner)
    {
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "dynamic-ports";

    private (int Start, int Count) Declared => (_declaration.Start, _declaration.Count);

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        List<PlannedChange> changes = [];
        foreach (var family in Families)
        {
            var active = await ReadActive(family, cancellationToken).ConfigureAwait(false);
            if (active != Declared)
            {
                changes.Add(Change(family, $"set the dynamic TCP ports of {family} to {Text(Declared)} instead of {Text(active)}"));
            }
            else if (await Read(family, Persistent, cancellationToken).ConfigureAwait(false) != Declared)
            {
                changes.Add(Change(family, $"store the dynamic TCP ports of {family}, {Text(Declared)}, for the next start"));
            }
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private static string Text((int Start, int Count) range) => string.Create(CultureInfo.InvariantCulture, $"{range.Start} + {range.Count}");

    private static int? Value(string line) => line.LastIndexOf(':', StringComparison.Ordinal) is >= 0 and var colon
        && int.TryParse(line.AsSpan(colon + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private PlannedChange Change(string family, string description) =>
        StepGuard.Change(description, ChangePrivilege.Elevated, async token => await Write(family, token).ConfigureAwait(false));

    private async Task Write(string family, CancellationToken cancellationToken)
    {
        // WHY: The persistent store also changes the range in use.
        _ = await Netsh.Run(
            _runner,
            $"Setting the dynamic TCP ports of {family}",
            [
                "interface", family, "set", "dynamicportrange", "protocol=tcp", string.Create(CultureInfo.InvariantCulture, $"startport={_declaration.Start}"),
                string.Create(CultureInfo.InvariantCulture, $"numberofports={_declaration.Count}"), $"store={Persistent}",
            ],
            cancellationToken).ConfigureAwait(false);
        if (await ReadActive(family, cancellationToken).ConfigureAwait(false) != Declared || await Read(family, Persistent, cancellationToken).ConfigureAwait(false) != Declared)
        {
            throw new InvalidOperationException($"Windows did not keep the dynamic TCP ports of {family}.");
        }
    }

    private async Task<(int Start, int Count)> ReadActive(string family, CancellationToken cancellationToken) =>
        await Read(family, "active", cancellationToken).ConfigureAwait(false) ?? throw NotUnderstood();

    /// <summary>Reads a range, or <see langword="null"/> when the store has none, as the persistent one of a new Windows.</summary>
    private async Task<(int Start, int Count)?> Read(string family, string store, CancellationToken cancellationToken)
    {
        var output = await Netsh.Run(
            _runner,
            $"Reading the {store} dynamic TCP ports of {family}",
            ["interface", family, "show", "dynamicportrange", "protocol=tcp", $"store={store}"],
            cancellationToken).ConfigureAwait(false);

        // WHY: Windows translates the names of both values, so only their order and the colon identify them.
        int[] values = [.. HostProgram.Lines(output).Select(Value).OfType<int>()];
        return values switch
        {
            [] => null,
            [var start, var count] => (start, count),
            _ => throw NotUnderstood(),
        };
    }

    private static InvalidOperationException NotUnderstood() => new("netsh printed a dynamic port range that is not understood.");
}
