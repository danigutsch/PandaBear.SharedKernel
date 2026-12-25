namespace SharedKernel.Packages;

/// <summary>What an apply run did with one pending external asset.</summary>
public sealed class ExternalAssetOutcome
{
    /// <summary>Creates the record of one attempt.</summary>
    internal ExternalAssetOutcome(ExternalAsset asset, bool installed, string? detail)
    {
        Asset = asset;
        Installed = installed;
        Detail = detail;
    }

    /// <summary>Gets the asset as it was planned.</summary>
    public ExternalAsset Asset { get; }

    /// <summary>Gets whether the asset was installed. When it was not, the previous installation is unchanged.</summary>
    public bool Installed { get; }

    /// <summary>
    /// Gets why the asset was not installed, or for an installed archive where the previous tree is kept:
    /// <c>previous tree kept at &lt;path&gt;</c>. The text can carry a path; escape it before printing.
    /// </summary>
    public string? Detail { get; }
}
