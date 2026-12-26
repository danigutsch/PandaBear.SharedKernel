using System.Globalization;
using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Sets the standby and hibernate timeouts of the active Windows power scheme on mains power, and activates them. It never selects another
/// scheme, and it stops when another scheme becomes active. A marker makes a later run activate settings that an interrupted run wrote.
/// </summary>
public sealed class AcPowerStep : IConvergenceStep
{
    /// <summary>The standby timeout of Windows.</summary>
    internal static readonly Guid Standby = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    /// <summary>The hibernate timeout of Windows.</summary>
    internal static readonly Guid Hibernate = new("9d7815a6-7ee4-497e-8888-515a05f02364");

    private readonly (Guid Id, string Name, uint Seconds)[] _settings;
    private readonly IAcPowerStore _store;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The timeouts.</param>
    /// <param name="store">The power schemes of the host, such as a <see cref="WindowsAcPowerStore"/> with the marker key of the declaration.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public AcPowerStep(AcPowerDeclaration declaration, IAcPowerStore store)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(store);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _settings = [(Standby, "standby", declaration.StandbySeconds), (Hibernate, "hibernate", declaration.HibernateSeconds)];
        _store = store;
    }

    /// <inheritdoc />
    public string Name => "power";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(() =>
    {
        var scheme = _store.ActiveScheme();
        var pending = _settings.Where(setting => _store.Read(scheme, setting.Id) != setting.Seconds).ToArray();
        var needsActivation = _store.NeedsActivation(scheme);
        RequireActive(scheme);
        if (pending.Length == 0 && !needsActivation)
        {
            return Task.FromResult(StepObservation.Satisfied());
        }

        return Task.FromResult(StepObservation.Changes(
        [
            .. pending.Select(setting => StepGuard.Change(
                string.Create(CultureInfo.InvariantCulture, $"set the {setting.Name} timeout on mains power of the scheme {scheme} to {setting.Seconds} seconds"),
                ChangePrivilege.Elevated,
                _ =>
                {
                    Write(scheme, setting.Id, setting.Seconds);
                    return Task.CompletedTask;
                })),
            StepGuard.Change(
                $"activate the settings of the scheme {scheme}",
                ChangePrivilege.Elevated,
                async token => await Activate(scheme, token).ConfigureAwait(false)),
        ]));
    }).ConfigureAwait(false);

    private void Write(Guid scheme, Guid setting, uint seconds)
    {
        RequireActive(scheme);

        // WHY: A run that stops after the write would otherwise leave a value that reads as converged and that Windows does not use.
        _store.SetPending(scheme, true);
        _store.Write(scheme, setting, seconds);
    }

    private async Task Activate(Guid scheme, CancellationToken cancellationToken)
    {
        RequireActive(scheme);
        await _store.ActivateCurrent(cancellationToken).ConfigureAwait(false);
        if (_settings.Any(setting => _store.Read(scheme, setting.Id) != setting.Seconds))
        {
            throw new InvalidOperationException("The power scheme did not keep the timeouts.");
        }

        RequireActive(scheme);
        _store.SetPending(scheme, false);
    }

    private void RequireActive(Guid scheme)
    {
        if (_store.ActiveScheme() != scheme)
        {
            throw new InvalidOperationException("Another power scheme became active. Plan again before an apply.");
        }
    }
}
