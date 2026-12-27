namespace SharedKernel.Android;

/// <summary>Whether a phone can be read.</summary>
public enum PhoneSelectionStatus
{
    /// <summary>No selected and authorized phone is attached.</summary>
    Absent = 0,

    /// <summary>Nothing is attached, but an endpoint is configured that a run with permission to connect would try.</summary>
    ConnectionPending = 1,

    /// <summary>The phone is attached.</summary>
    Attached = 2,
}
