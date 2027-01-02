using System.Xml.Linq;

namespace SharedKernel.Versioning;

/// <summary>Packs all SharedKernel projects into a local package directory.</summary>
internal static class ReleasePack
{
    private static readonly Uri NuGetSourceUrl = new(string.Concat("https://api.nuget.org", "/v3/index.json"));

    /// <summary>
    /// Packs the projects with the requested versions, validated against <paramref name="baselineVersion"/> when one is
    /// given, optionally verifies restore from the resulting feed, with NuGet Audit of the packages and of the packages that
    /// the tools carry, and returns the package directory.
    /// </summary>
    /// <exception cref="ArgumentException">No SharedKernel projects are found.</exception>
    public static async Task<string> Run(
        ExternalCommands commands,
        PackOptions options,
        bool verifyRestore,
        string? baselineVersion,
        TextWriter output,
        CancellationToken ct)
    {
        var packageDirectory = PackPlanner.ResolvePackageDirectory(options);
        PackPlanner.EnsurePackageVersionDoesNotExist(packageDirectory, options.Version);

        Directory.CreateDirectory(packageDirectory);
        var projects = PackPlanner.FindProjects(options.RepoRoot);
        if (projects.Length == 0)
        {
            throw new ArgumentException("No SharedKernel projects found.");
        }

        var solution = Path.Combine(packageDirectory, ".pack.slnx");
        new XDocument(new XElement("Solution", projects.Select(project =>
            new XElement("Project", new XAttribute("Path", Path.GetFullPath(project)))))).Save(solution);
        await commands.Run(
            "dotnet",
            PackPlanner.CreatePackArguments(
                solution, options, packageDirectory,
                string.IsNullOrWhiteSpace(baselineVersion) ? null : "true",
                baselineVersion),
            options.RepoRoot,
            ct).ConfigureAwait(false);

        if (verifyRestore)
        {
            var feed = new CandidateFeed(packageDirectory, options.Version, NuGetSourceUrl, UpstreamPackages.Read(options.RepoRoot));
            await VerifyLocalFeed(commands, feed, RepositoryFrameworks.Read(options.RepoRoot), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync(("SharedKernel packages: " + packageDirectory).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        return packageDirectory;
    }

    private static async Task VerifyLocalFeed(ExternalCommands commands, CandidateFeed feed, IReadOnlyList<string> frameworks, CancellationToken ct)
    {
        var (packageDirectory, version, _, _) = feed;
        var packages = Directory.GetFiles(packageDirectory, "PandaBear.SharedKernel.*.nupkg")
            .Where(path => !path.EndsWith(".symbols.nupkg", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (packages.Length == 0)
        {
            throw new ArgumentException($"No SharedKernel packages found in {packageDirectory}");
        }

        var allIds = feed.ReadPackageIds(packages);
        var tools = packages.Where(ToolPackageCheck.IsToolPackage).ToArray();
        var packageIds = feed.ReadPackageIds([.. packages.Except(tools)]);
        var restoreDirectory = Path.Combine(packageDirectory, ".restore-check");
        if (Directory.Exists(restoreDirectory))
        {
            Directory.Delete(restoreDirectory, recursive: true);
        }

        Directory.CreateDirectory(restoreDirectory);
        await LocalFeed.WriteRestoreProject(restoreDirectory, packageIds, version, frameworks).ConfigureAwait(false);
        await feed.WriteNuGetConfig(restoreDirectory, allIds).ConfigureAwait(false);
        var packageCache = Path.Combine(restoreDirectory, "packages");
        await commands.Run(
            "dotnet",
            [
                "restore",
                Path.Combine(restoreDirectory, "SharedKernel.LocalFeedRestore.csproj"),
                "--configfile",
                Path.Combine(restoreDirectory, "NuGet.config"),
                "--packages",
                packageCache,
                "--no-cache",
                "-p:RestorePackagesWithLockFile=false",
            ],
            null,
            ct).ConfigureAwait(false);

        await ToolPackageCheck.Audit(Path.Combine(restoreDirectory, "tool-audit"), feed, packages, commands, TextWriter.Null, ct)
            .ConfigureAwait(false);
        foreach (var tool in tools)
        {
            var id = feed.ReadPackageIds(tool).Single();
            await commands.Run("dotnet", ["tool", "install", id, "--version", version,
                "--tool-path", Path.Combine(restoreDirectory, "tools", id), "--configfile",
                Path.Combine(restoreDirectory, "NuGet.config"), "--no-cache"], restoreDirectory, ct).ConfigureAwait(false);
        }

        var missing = packageIds.Where(packageId => !LocalFeed.PackageWasRestored(packageCache, packageId, version)).ToArray();
        if (missing.Length > 0)
        {
            throw new ArgumentException("packages not restored from local feed: " + string.Join(", ", missing));
        }
    }
}
