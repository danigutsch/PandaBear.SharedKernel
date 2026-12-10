using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool;

/// <summary>The programs the site store runs, found only when a value is first needed.</summary>
/// <param name="OpenSops">Opens the sops adapter, or returns <see langword="null"/> when the program is missing.</param>
/// <param name="FindGit">Returns the absolute path of git, or <see langword="null"/> when it is missing.</param>
/// <param name="Runner">Runs git.</param>
internal sealed record SiteStoreTools(Func<ISopsTool?> OpenSops, Func<string?> FindGit, IToolRunner Runner)
{
    /// <summary>Gets the real programs, found on the path.</summary>
    internal static SiteStoreTools System { get; } = Over(PathExecutableResolver.Default);

    /// <summary>Creates the tools over a resolver that finds programs.</summary>
    /// <param name="resolver">Finds sops and git.</param>
    internal static SiteStoreTools Over(IExecutableResolver resolver)
        => new(() => resolver.Find("sops") is { } sops ? new ProcessSopsTool(new SystemToolRunner(), sops) : null, () => resolver.Find("git"), new SystemToolRunner());
}
