namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Power schemes in memory.</summary>
internal sealed class FakePowerStore : IAcPowerStore
{
    private readonly Dictionary<Guid, uint> _seconds = [];

    /// <summary>Gets whether the written settings were activated.</summary>
    public bool IsActivated { get; private set; }

    /// <inheritdoc />
    public Guid ActiveScheme() => new("aaaaaaaa-0000-0000-0000-000000000001");

    /// <inheritdoc />
    public uint Read(Guid scheme, Guid setting) => _seconds.GetValueOrDefault(setting, 900u);

    /// <inheritdoc />
    public void Write(Guid scheme, Guid setting, uint seconds) => _seconds[setting] = seconds;

    /// <inheritdoc />
    public bool NeedsActivation(Guid scheme) => false;

    /// <inheritdoc />
    public void SetPending(Guid scheme, bool pending)
    {
    }

    /// <inheritdoc />
    public Task ActivateCurrent(CancellationToken cancellationToken)
    {
        IsActivated = true;
        return Task.CompletedTask;
    }
}
