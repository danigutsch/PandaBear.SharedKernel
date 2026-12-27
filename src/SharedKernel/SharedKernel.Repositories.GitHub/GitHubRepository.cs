using SharedKernel.Forge;

namespace SharedKernel.Repositories.GitHub;

/// <summary>Applies the GitHub rule of <see cref="RepositoryName"/> for the clients of this library.</summary>
internal static class GitHubRepository
{
    /// <summary>Returns whether <paramref name="repository"/> is an <c>owner/name</c> that GitHub can hold.</summary>
    public static bool IsValid(string repository) => RepositoryName.IsValid(repository, ForgeKind.GitHub);
}
