namespace SharedKernel.Android;

/// <summary>The phone that <see cref="AdbClient.Select"/> chose, or why there is none.</summary>
public sealed class PhoneSelection
{
    /// <summary>Creates the outcome of a selection.</summary>
    internal PhoneSelection(PhoneSelectionStatus status, AdbDevice? device)
    {
        Status = status;
        Device = device;
    }

    /// <summary>Gets the outcome.</summary>
    public PhoneSelectionStatus Status { get; }

    /// <summary>Gets the phone when it is attached, else <see langword="null"/>.</summary>
    public AdbDevice? Device { get; }

    /// <summary>Gets the selection without a phone but with an endpoint to connect to.</summary>
    internal static PhoneSelection Waiting { get; } = new(PhoneSelectionStatus.ConnectionPending, device: null);

    /// <summary>Gets the selection without a phone.</summary>
    internal static PhoneSelection Missing { get; } = new(PhoneSelectionStatus.Absent, device: null);
}
