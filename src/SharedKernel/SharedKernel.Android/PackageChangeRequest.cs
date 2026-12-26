namespace SharedKernel.Android;

/// <summary>A change of preinstalled packages on one phone.</summary>
public sealed record PackageChangeRequest
{
    /// <summary>Gets what to do.</summary>
    public required PackageAction Action { get; init; }

    /// <summary>Gets the reviewed packages. An undo needs every package that is still changed.</summary>
    public required PackageList List { get; init; }

    /// <summary>Gets the serial that adb selects the phone with.</summary>
    public required AdbSerial Serial { get; init; }

    /// <summary>Gets the serial that the phone must report for its hardware, before each command and in the same shell.</summary>
    public required AdbSerial HardwareSerial { get; init; }

    /// <summary>Gets packages that are never removed or disabled, besides the ones that Android itself needs.</summary>
    public IReadOnlyList<string> ProtectedPackages { get; init; } = [];

    /// <summary>Gets the owner-only directory with the undo receipt of this phone and user.</summary>
    public required string StateDirectory { get; init; }

    /// <summary>Gets the Android user whose packages change.</summary>
    public int User { get; init; }

    /// <summary>Gets a value indicating whether the phone is changed. Otherwise the pending changes are only reported.</summary>
    public bool Apply { get; init; }
}
