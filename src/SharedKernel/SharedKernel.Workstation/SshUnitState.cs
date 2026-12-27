namespace SharedKernel.Workstation;

/// <summary>What systemd reports about one unit of the SSH server.</summary>
/// <param name="IsLoaded">Whether the unit exists.</param>
/// <param name="IsActive">Whether it runs or listens.</param>
/// <param name="IsEnabled">Whether it starts with the system.</param>
/// <param name="NeedsReload">Whether systemd still uses an earlier version of its files.</param>
internal sealed record SshUnitState(bool IsLoaded, bool IsActive, bool IsEnabled, bool NeedsReload)
{
    /// <summary>The properties that <see cref="Parse"/> needs.</summary>
    public const string Properties = "--property=LoadState,ActiveState,UnitFileState,NeedDaemonReload";

    /// <summary>Gets whether the unit runs now, and is neither starting nor waiting for its next start.</summary>
    public bool IsRunning { get; init; }

    /// <summary>Gets whether the unit accepts connections now or after the next start.</summary>
    public bool IsOn => IsActive || IsEnabled;

    /// <summary>Reads the output of <c>systemctl show</c>.</summary>
    /// <exception cref="InvalidOperationException">A property is missing.</exception>
    public static SshUnitState Parse(string unit, string output)
    {
        var fields = HostProgram.Lines(output)
            .Select(static line => line.Split('=', 2))
            .Where(static field => field.Length == 2)
            .DistinctBy(static field => field[0])
            .ToDictionary(static field => field[0], static field => field[1], StringComparer.Ordinal);
        return new SshUnitState(
            Field("LoadState") != "not-found",
            Field("ActiveState") is not ("inactive" or "failed"),
            Field("UnitFileState").StartsWith("enabled", StringComparison.Ordinal),
            Field("NeedDaemonReload") == "yes")
        {
            IsRunning = Field("ActiveState") is "active" or "reloading",
        };

        string Field(string name) =>
            fields.TryGetValue(name, out var value) ? value : throw new InvalidOperationException($"systemctl printed no {name} for {unit}.");
    }
}
