namespace SharedKernel.Android;

/// <summary>What a receipt records for one package.</summary>
/// <param name="OriginalMode">The mode before the first change: 0 default or 1 enabled.</param>
/// <param name="Operation">One of the operations of this type.</param>
internal sealed record PackageChange(int OriginalMode, string Operation)
{
    /// <summary>The package was removed, or its removal started.</summary>
    public const string Remove = "remove";

    /// <summary>The package was disabled, or that started.</summary>
    public const string Disable = "disable";

    /// <summary>The package is being installed again.</summary>
    public const string Restoring = "restoring";
}
