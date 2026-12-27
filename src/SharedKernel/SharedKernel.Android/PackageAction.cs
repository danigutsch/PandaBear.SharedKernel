namespace SharedKernel.Android;

/// <summary>What to do with the preinstalled packages of a list.</summary>
public enum PackageAction
{
    /// <summary>Uninstall the packages for the user, or disable one that Android protects. Android can delete the data of the app.</summary>
    Remove = 0,

    /// <summary>Disable the packages for the user. The data of the app stays.</summary>
    Disable = 1,

    /// <summary>Return the packages that an earlier run changed to their original state.</summary>
    Undo = 2,
}
