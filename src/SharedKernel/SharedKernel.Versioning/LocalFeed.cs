using System.IO.Compression;
using System.Xml.Linq;

namespace SharedKernel.Versioning;

/// <summary>
/// Builds and validates local package-feed assets for SharedKernel package sets.
/// </summary>
public static class LocalFeed
{
    /// <summary>
    /// Reads package IDs from NuGet package files and validates their SharedKernel dependency versions.
    /// </summary>
    /// <param name="packages">Package file paths.</param>
    /// <param name="version">Expected package version.</param>
    /// <returns>Sorted package IDs.</returns>
    /// <exception cref="ArgumentException">Thrown when package metadata is missing or invalid.</exception>
    public static string[] ReadPackageIds(string[] packages, string version) => ReadPackageIds(packages, version, UpstreamPackages.None);

    /// <summary>Reads the sorted package IDs, and accepts another version of a dependency that is not one of the packages when <paramref name="upstream"/> provides exactly that version.</summary>
    /// <exception cref="ArgumentException">Package metadata is missing or invalid.</exception>
    internal static string[] ReadPackageIds(string[] packages, string version, UpstreamPackages upstream) =>
        [.. ReadPackagePaths(packages, version, upstream: upstream).Keys.Order(StringComparer.Ordinal)];

    /// <summary>Maps validated package identifiers to their original archive paths.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="packages"/> is null.</exception>
    /// <exception cref="ArgumentException">The package metadata or version is invalid.</exception>
    internal static Dictionary<string, string> ReadPackagePaths(string[] packages, string version, bool requireCoordinatedDependencies = true, UpstreamPackages? upstream = null)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        var packagePaths = new Dictionary<string, string>(StringComparer.Ordinal);
        List<(string Package, string Id, string Version)> dependencies = [];
        foreach (var package in packages)
        {
            using var archive = ZipFile.OpenRead(package);
            var document = ReadNuspec(archive, package);
            var packageId = RequiredElement(document, "id", package);
            var packageVersion = RequiredElement(document, "version", package);
            if (packageVersion != version)
            {
                throw new ArgumentException($"{package}: expected version {version}, found {packageVersion}");
            }

            dependencies.AddRange(document.Descendants()
                .Where(static element => element.Name.LocalName == "dependency")
                .Select(element => (package, element.Attribute("id")?.Value ?? string.Empty, element.Attribute("version")?.Value ?? string.Empty)));
            if (!packagePaths.TryAdd(packageId, package))
            {
                throw new ArgumentException("duplicate packages: " + packageId);
            }
        }

        if (requireCoordinatedDependencies)
        {
            RequireCoordinatedDependencies(dependencies, packagePaths, version, upstream ?? UpstreamPackages.None);
        }

        return packagePaths;
    }

    private static void RequireCoordinatedDependencies(
        List<(string Package, string Id, string Version)> dependencies, Dictionary<string, string> packages, string version, UpstreamPackages upstream)
    {
        foreach (var (package, id, found) in dependencies)
        {
            if (id.StartsWith(UpstreamPackages.PackagePrefix, StringComparison.Ordinal) && found != version && (packages.ContainsKey(id) || !upstream.Provides(id, found)))
            {
                throw new ArgumentException($"{package}: expected {id} dependency version {version}, found {found}");
            }
        }
    }

    /// <summary>Reads the single nuspec entry in a package archive.</summary>
    /// <exception cref="ArgumentException">The archive has no nuspec or has multiple nuspecs.</exception>
    internal static XDocument ReadNuspec(ZipArchive archive, string package)
    {
        var entries = archive.Entries.Where(static entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).ToArray();
        if (entries.Length != 1)
        {
            throw new ArgumentException($"{package}: expected one .nuspec, found {entries.Length}");
        }

        using var stream = entries[0].Open();
        return XDocument.Load(stream);
    }

    /// <summary>
    /// Determines whether a package version exists in a scratch package cache.
    /// </summary>
    /// <param name="packageCache">The package cache directory.</param>
    /// <param name="packageId">The package ID.</param>
    /// <param name="version">The package version.</param>
    /// <returns><see langword="true" /> when the package version was restored.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="packageCache"/>, <paramref name="packageId"/>, or <paramref name="version"/> is <see langword="null"/>, empty, or white-space.</exception>
    public static bool PackageWasRestored(string packageCache, string packageId, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageCache);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        if (!Directory.Exists(packageCache))
        {
            return false;
        }

        return Directory.EnumerateDirectories(packageCache)
            .Where(directory => string.Equals(Path.GetFileName(directory), packageId, StringComparison.OrdinalIgnoreCase))
            .Any(directory => Directory.EnumerateDirectories(directory)
                .Any(versionDirectory => string.Equals(Path.GetFileName(versionDirectory), version, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Writes a scratch restore project for local-feed validation. It treats warnings as errors and audits every direct and
    /// transitive package at NuGet's default level, so an advisory of any severity, or an audit that gets no vulnerability data,
    /// fails the restore.
    /// </summary>
    /// <param name="restoreDirectory">The scratch restore directory.</param>
    /// <param name="packageIds">The package IDs to reference.</param>
    /// <param name="version">The package version.</param>
    /// <param name="frameworks">The target frameworks of the restore project, such as <c>net11.0</c>; it restores each of them.</param>
    /// <returns>A task that completes when the project file is written.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="restoreDirectory"/> or <paramref name="version"/> is <see langword="null"/>, empty, or white-space, or
    /// <paramref name="frameworks"/> is empty or has a blank entry.
    /// </exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="packageIds"/> is <see langword="null"/>.</exception>
    public static async Task WriteRestoreProject(string restoreDirectory, string[] packageIds, string version, IReadOnlyList<string> frameworks)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(restoreDirectory);
        ArgumentNullException.ThrowIfNull(packageIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(frameworks);
        if (frameworks.Count == 0 || frameworks.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("The restore project needs at least one target framework, and none may be blank.", nameof(frameworks));
        }

        foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        {
            await File.WriteAllTextAsync(Path.Combine(restoreDirectory, name), "<Project />" + Environment.NewLine).ConfigureAwait(false);
        }

        var references = string.Join(
            Environment.NewLine,
            packageIds.Select(packageId => "    <PackageReference Include=\"" + packageId + "\" Version=\"" + version + "\" />"));
        var project = $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFrameworks>{string.Join(';', frameworks)}</TargetFrameworks>
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                <NuGetAudit>true</NuGetAudit>
                <NuGetAuditMode>all</NuGetAuditMode>
              </PropertyGroup>
              <ItemGroup>
            """ + Environment.NewLine + references + Environment.NewLine + """
              </ItemGroup>
            </Project>
            """;
        await File.WriteAllTextAsync(Path.Combine(restoreDirectory, "SharedKernel.LocalFeedRestore.csproj"), project).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes a NuGet configuration that maps SharedKernel packages to a local package directory and every other package to
    /// <paramref name="nugetSourceUrl" />, which is also its only audit source. Without an audit source NuGet audits against the
    /// package sources and suppresses NU1905, and the local directory provides no vulnerability data; with one, a restore that
    /// cannot get vulnerability data from it reports NU1900 or NU1905.
    /// </summary>
    /// <param name="restoreDirectory">The scratch restore directory.</param>
    /// <param name="packageDirectory">The local package directory.</param>
    /// <param name="packageIds">The package IDs restored from the local feed.</param>
    /// <param name="nugetSourceUrl">The NuGet source URL of every other package and of the vulnerability data.</param>
    /// <returns>A task that completes when the configuration file is written.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="restoreDirectory"/> or <paramref name="packageDirectory"/> is <see langword="null"/>, empty, or white-space, or <paramref name="nugetSourceUrl"/> is not absolute.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="packageIds"/> or <paramref name="nugetSourceUrl"/> is <see langword="null"/>.</exception>
    public static async Task WriteNuGetConfig(string restoreDirectory, string packageDirectory, string[] packageIds, Uri nugetSourceUrl) =>
        await WriteNuGetConfig(restoreDirectory, packageDirectory, packageIds, nugetSourceUrl, UpstreamPackages.None).ConfigureAwait(false);

    /// <summary>Writes the configuration, and maps each package of <paramref name="upstream"/> only to a verified copy of it below the restore directory.</summary>
    /// <exception cref="ArgumentException">A directory is blank, or <paramref name="nugetSourceUrl"/> is not absolute.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="packageIds"/> or <paramref name="nugetSourceUrl"/> is <see langword="null"/>.</exception>
    internal static async Task WriteNuGetConfig(string restoreDirectory, string packageDirectory, string[] packageIds, Uri nugetSourceUrl, UpstreamPackages upstream)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(restoreDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageDirectory);
        ArgumentNullException.ThrowIfNull(packageIds);
        ArgumentNullException.ThrowIfNull(nugetSourceUrl);
        if (!nugetSourceUrl.IsAbsoluteUri)
        {
            throw new ArgumentException("NuGet source URL must be absolute.", nameof(nugetSourceUrl));
        }

        var configuration = new XElement("configuration",
            new XElement("packageSources",
                new XElement("clear"),
                new XElement("add",
                    new XAttribute("key", "sharedkernel-local"),
                    new XAttribute("value", Path.GetFullPath(packageDirectory))),
                new XElement("add",
                    new XAttribute("key", "nuget.org"),
                    new XAttribute("value", nugetSourceUrl.AbsoluteUri),
                    new XAttribute("protocolVersion", "3"))),
            new XElement("auditSources",
                new XElement("clear"),
                new XElement("add",
                    new XAttribute("key", "nuget.org"),
                    new XAttribute("value", nugetSourceUrl.AbsoluteUri))),
            new XElement("packageSourceMapping",
                new XElement("packageSource",
                    new XAttribute("key", "sharedkernel-local"),
                    new XElement("package", new XAttribute("pattern", "PandaBear.SharedKernel.*")),
                    packageIds.Select(packageId => new XElement("package", new XAttribute("pattern", packageId)))),
                new XElement("packageSource",
                    new XAttribute("key", "nuget.org"),
                    new XElement("package", new XAttribute("pattern", "*")))));

        // WHY: NuGet prefers the mapping of an exact ID over a pattern, so an upstream package comes only from the upstream feed.
        string[] upstreamIds = [.. upstream.PackageIds.Except(packageIds, StringComparer.OrdinalIgnoreCase)];
        if (upstreamIds.Length > 0)
        {
            var upstreamDirectory = Path.Combine(Path.GetFullPath(restoreDirectory), "upstream");
            upstream.CopyTo(upstreamDirectory, upstreamIds);
            configuration.Element("packageSources")!.Add(new XElement("add", new XAttribute("key", "sharedkernel-upstream"), new XAttribute("value", upstreamDirectory)));
            configuration.Element("packageSourceMapping")!.Add(new XElement("packageSource", new XAttribute("key", "sharedkernel-upstream"),
                upstreamIds.Select(static packageId => new XElement("package", new XAttribute("pattern", packageId)))));
        }

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), configuration);
        await File.WriteAllTextAsync(Path.Combine(restoreDirectory, "NuGet.config"), document + Environment.NewLine).ConfigureAwait(false);
    }

    private static string RequiredElement(XDocument document, string elementName, string package)
    {
        var value = document.Descendants().FirstOrDefault(element => element.Name.LocalName == elementName)?.Value;
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{package}: missing {elementName}");
        }

        return value.Trim();
    }

}
