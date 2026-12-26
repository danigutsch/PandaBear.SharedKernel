namespace SharedKernel.Workstation;

/// <summary>
/// The power schemes of a Windows host, and a marker that says that a scheme holds written settings that Windows has not activated yet. A
/// method that fails throws <see cref="InvalidOperationException"/>, <see cref="System.ComponentModel.Win32Exception"/>, or
/// <see cref="UnauthorizedAccessException"/>.
/// </summary>
public interface IAcPowerStore
{
    /// <summary>Returns the active power scheme.</summary>
    /// <returns>The identity of the scheme.</returns>
    Guid ActiveScheme();

    /// <summary>Reads a timeout of the sleep group on mains power.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="setting">The setting.</param>
    /// <returns>The timeout in seconds; 0 means never.</returns>
    uint Read(Guid scheme, Guid setting);

    /// <summary>Writes a timeout of the sleep group on mains power, without activating it.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="seconds">The timeout in seconds; 0 means never.</param>
    void Write(Guid scheme, Guid setting, uint seconds);

    /// <summary>Reports whether the marker says that written settings of a scheme await their activation.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>Whether the scheme has the marker.</returns>
    bool NeedsActivation(Guid scheme);

    /// <summary>Sets or removes the marker of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="pending">Whether written settings await their activation.</param>
    void SetPending(Guid scheme, bool pending);

    /// <summary>Makes Windows apply the settings of the scheme that is active.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The running work.</returns>
    Task ActivateCurrent(CancellationToken cancellationToken);
}
