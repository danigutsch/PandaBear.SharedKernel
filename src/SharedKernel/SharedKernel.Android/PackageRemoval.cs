namespace SharedKernel.Android;

/// <summary>How Android answered an uninstall.</summary>
internal enum PackageRemoval
{
    /// <summary>The package is gone for the user.</summary>
    Removed = 0,

    /// <summary>The package was already gone.</summary>
    AlreadyAbsent = 1,

    /// <summary>Android protects the package.</summary>
    Protected = 2,
}
