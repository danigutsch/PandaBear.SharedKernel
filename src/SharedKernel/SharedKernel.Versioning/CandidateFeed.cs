namespace SharedKernel.Versioning;

/// <summary>The directory that holds the packages of one candidate, and where every other package comes from.</summary>
/// <param name="Directory">The package directory.</param>
/// <param name="Version">The version of every package in it.</param>
/// <param name="NuGetSource">The source of the packages that are not SharedKernel packages, and of the vulnerability data.</param>
/// <param name="Upstream">The SharedKernel packages of other repositories.</param>
internal sealed record CandidateFeed(string Directory, string Version, Uri NuGetSource, UpstreamPackages Upstream)
{
    /// <summary>Returns the sorted IDs of <paramref name="packages"/> and validates their versions and SharedKernel dependencies.</summary>
    /// <exception cref="ArgumentException">Package metadata is missing or invalid.</exception>
    public string[] ReadPackageIds(params string[] packages) => LocalFeed.ReadPackageIds(packages, Version, Upstream);

    /// <summary>Writes the NuGet configuration of a restore in <paramref name="directory"/> that takes <paramref name="packageIds"/> from this feed.</summary>
    public async Task WriteNuGetConfig(string directory, string[] packageIds) =>
        await LocalFeed.WriteNuGetConfig(directory, Directory, packageIds, NuGetSource, Upstream).ConfigureAwait(false);
}
