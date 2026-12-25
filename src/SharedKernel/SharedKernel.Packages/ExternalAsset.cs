namespace SharedKernel.Packages;

/// <summary>A declared external asset whose installed state does not match its pin.</summary>
public sealed class ExternalAsset
{
    /// <summary>Creates the entry for an asset that is not installed.</summary>
    internal ExternalAsset(ExternalAssetKind kind, string target, bool replaces, string? problem)
    {
        Kind = kind;
        Target = target;
        Replaces = replaces;
        Problem = problem;
    }

    /// <summary>Gets how the asset is installed.</summary>
    public ExternalAssetKind Kind { get; }

    /// <summary>Gets the declared target path, relative to the home directory.</summary>
    public string Target { get; }

    /// <summary>
    /// Gets whether something exists at the target. Installing replaces it, whether or not it is an earlier installation of
    /// this asset; <see langword="false"/> when the target is absent.
    /// </summary>
    public bool Replaces { get; }

    /// <summary>
    /// Gets why the asset cannot be installed as the target stands, such as an unreadable file, a link on the path, or a file
    /// where a directory is required; or <see langword="null"/> when it can be installed. The text can carry a path; escape
    /// it before printing.
    /// </summary>
    public string? Problem { get; }
}
