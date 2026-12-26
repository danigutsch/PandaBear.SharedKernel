using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>The properties that <c>systemctl --user show</c> reported for one unit.</summary>
internal sealed class EngineUnitStatus
{
    private readonly Dictionary<string, string> _properties;

    private EngineUnitStatus(Dictionary<string, string> properties) => _properties = properties;

    /// <summary>Gets whether the unit is loaded, enabled, and active.</summary>
    public bool IsRunning => this["LoadState"] == "loaded" && this["UnitFileState"] == "enabled" && this["ActiveState"] == "active";

    /// <summary>Gets whether the unit neither runs nor starts by itself. One that does not exist, or that is masked, does neither.</summary>
    public bool IsOff =>
        this["ActiveState"] is "inactive" or "failed" && !this["UnitFileState"].StartsWith("enabled", StringComparison.Ordinal);

    /// <summary>Gets the sockets, timers, and paths that start the unit when they are active.</summary>
    public string[] Triggers => this["TriggeredBy"].Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Gets a property, or an empty text when it was not reported.</summary>
    /// <param name="name">The name of the property.</param>
    public string this[string name] => _properties.GetValueOrDefault(name, string.Empty);

    /// <summary>Reads the properties of a unit. A unit that does not exist has the <c>LoadState</c> <c>not-found</c>.</summary>
    /// <param name="runner">Runs <c>systemctl</c>.</param>
    /// <param name="name">The name of the unit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException"><c>systemctl</c> failed.</exception>
    public static async Task<EngineUnitStatus> Read(IProcessRunner runner, string name, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(
            "/usr/bin/systemctl", "--user", "show", "--property=LoadState,UnitFileState,ActiveState,Listen,TriggeredBy", name);
        var output = await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);

        // WHY: A socket with several addresses has one Listen line for each, and all of them must be compared.
        EngineUnitStatus status = new(HostProgram.Lines(output.StandardOutput)
            .Select(static line => line.Split('=', 2))
            .Where(static parts => parts.Length == 2)
            .GroupBy(static parts => parts[0], StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => string.Join('\n', group.Select(static parts => parts[1])), StringComparer.Ordinal));
        return output.ExitCode == 0 || status["LoadState"] == "not-found" ? status : throw HostProgram.Failed($"systemctl --user show {name}", output);
    }
}
