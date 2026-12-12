using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Custody;

/// <summary>The programs the site store runs, found only when a value is first needed.</summary>
public sealed class SiteStoreTools
{
    /// <summary>Creates the tools from the functions that find them.</summary>
    /// <param name="openSops">Opens the sops adapter, or returns <see langword="null"/> when the program is missing.</param>
    /// <param name="findGit">Returns the absolute path of git, or <see langword="null"/> when it is missing.</param>
    /// <param name="runner">Runs git.</param>
    internal SiteStoreTools(Func<ISopsTool?> openSops, Func<string?> findGit, IToolRunner runner)
    {
        OpenSops = openSops;
        FindGit = findGit;
        Runner = runner;
    }

    /// <summary>Gets the function that opens the sops adapter, or returns <see langword="null"/> when the program is missing.</summary>
    internal Func<ISopsTool?> OpenSops { get; }

    /// <summary>Gets the function that returns the absolute path of git, or <see langword="null"/> when it is missing.</summary>
    internal Func<string?> FindGit { get; }

    /// <summary>Gets the runner of git.</summary>
    internal IToolRunner Runner { get; }

    /// <summary>Gets the real programs, found on the path.</summary>
    public static SiteStoreTools System { get; } = Over(PathExecutableResolver.Default);

    /// <summary>Creates the tools over a resolver that finds programs.</summary>
    /// <param name="resolver">Finds sops and git.</param>
    internal static SiteStoreTools Over(IExecutableResolver resolver)
        => new(() => resolver.Find("sops") is { } sops ? new ProcessSopsTool(new SystemToolRunner(), sops) : null, () => resolver.Find("git"), new SystemToolRunner());
}
