using System.Globalization;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Power schemes in memory, which record every change.</summary>
internal sealed class FakePowerStore : IAcPowerStore
{
    private readonly Dictionary<Guid, uint> _seconds = new() { [AcPowerStep.Standby] = 900, [AcPowerStep.Hibernate] = 1800 };

    /// <summary>Gets or sets the active scheme.</summary>
    public Guid Scheme { get; set; } = new("aaaaaaaa-0000-0000-0000-000000000001");

    /// <summary>Gets or sets whether the marker is set.</summary>
    public bool IsPending { get; set; }

    /// <summary>Gets or sets what happens after a change.</summary>
    public Action<string> OnChange { get; set; } = static _ => { };

    /// <summary>Gets the changes so far.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Sets both timeouts without recording a change.</summary>
    public FakePowerStore With(uint standby, uint hibernate)
    {
        _seconds[AcPowerStep.Standby] = standby;
        _seconds[AcPowerStep.Hibernate] = hibernate;
        return this;
    }

    /// <inheritdoc />
    public Guid ActiveScheme() => Scheme;

    /// <inheritdoc />
    public uint Read(Guid scheme, Guid setting) => _seconds[setting];

    /// <inheritdoc />
    public bool NeedsActivation(Guid scheme) => IsPending;

    /// <inheritdoc />
    public void SetPending(Guid scheme, bool pending)
    {
        Record(pending ? "mark" : "unmark");
        IsPending = pending;
    }

    /// <inheritdoc />
    public void Write(Guid scheme, Guid setting, uint seconds)
    {
        Record(string.Create(CultureInfo.InvariantCulture, $"{(setting == AcPowerStep.Standby ? "standby" : "hibernate")}={seconds}"));
        _seconds[setting] = seconds;
    }

    /// <inheritdoc />
    public Task ActivateCurrent(CancellationToken cancellationToken)
    {
        Record("activate");
        return Task.CompletedTask;
    }

    private void Record(string change)
    {
        Changes.Add(change);
        OnChange(change);
    }
}
