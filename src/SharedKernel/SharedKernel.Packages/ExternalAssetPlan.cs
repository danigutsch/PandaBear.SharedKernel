namespace SharedKernel.Packages;

/// <summary>The declared external assets for one platform that are not installed as pinned.</summary>
public sealed class ExternalAssetPlan
{
    /// <summary>Creates a plan.</summary>
    internal ExternalAssetPlan(int declaredCount, IEnumerable<ExternalAsset> pending)
    {
        DeclaredCount = declaredCount;
        Pending = Array.AsReadOnly(pending.ToArray());
    }

    /// <summary>Gets how many assets the configuration declares for this platform.</summary>
    public int DeclaredCount { get; }

    /// <summary>Gets the assets to install, archives before executables, each in declaration order.</summary>
    public IReadOnlyList<ExternalAsset> Pending { get; }
}
