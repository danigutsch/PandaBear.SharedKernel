namespace SharedKernel.Packages;

/// <summary>How an external asset is installed.</summary>
public enum ExternalAssetKind
{
    /// <summary>An archive extracted as a complete directory tree.</summary>
    Archive,

    /// <summary>One executable file.</summary>
    Executable,
}
