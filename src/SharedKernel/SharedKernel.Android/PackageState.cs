namespace SharedKernel.Android;

/// <summary>The state of one package for one user.</summary>
/// <param name="IsInstalled">Whether the package is installed for the user.</param>
/// <param name="IsSystem">Whether the package came with the phone.</param>
/// <param name="IsEnabled">Whether the user can start the app.</param>
/// <param name="Mode">Android's <c>enabled=</c> value: 0 default, 1 enabled, 2 disabled, 3 disabled by the user, 4 disabled until used.</param>
internal readonly record struct PackageState(bool IsInstalled, bool IsSystem, bool IsEnabled, int Mode)
{
    /// <summary>The mode after <c>pm disable-user</c>.</summary>
    public const int DisabledByUser = 3;

    /// <summary>Gets a value indicating whether the user has the app and can start it.</summary>
    public bool IsActive => IsInstalled && IsEnabled;
}
