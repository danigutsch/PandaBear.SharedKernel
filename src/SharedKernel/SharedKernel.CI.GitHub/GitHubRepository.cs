using SharedKernel.Forge;

namespace SharedKernel.CI.GitHub;

/// <summary>Applies the GitHub rule of <see cref="RepositoryName"/> for the clients of this library.</summary>
internal static class GitHubRepository
{
    /// <summary>Splits <paramref name="repository"/> into its owner and name.</summary>
    /// <exception cref="ArgumentException">The value is not an <c>owner/name</c> that GitHub can hold.</exception>
    public static (string Owner, string Name) Parse(string repository, string parameterName) =>
        RepositoryName.Parse(repository, ForgeKind.GitHub, parameterName);
}
