namespace SharedKernel.Packages;

/// <summary>Supplies a locked set of Debian archives staged on the target Ubuntu host.</summary>
public sealed class AptBundle
{
    /// <summary>Snapshots archives supplied by the caller and the guest directory containing them.</summary>
    /// <param name="directory">Absolute POSIX path on the guest.</param>
    /// <param name="archives">Trusted archive identities and digests, including dependencies.</param>
    /// <exception cref="ArgumentNullException">The directory or archive sequence is null.</exception>
    public AptBundle(string directory, IEnumerable<AptArchive> archives)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(archives);
        Directory = directory;
        Archives = Array.AsReadOnly(archives.ToArray());
    }

    /// <summary>Gets the target directory containing the staged archives.</summary>
    public string Directory { get; }

    /// <summary>Gets the locked archives.</summary>
    public IReadOnlyList<AptArchive> Archives { get; }
}
