using System.Xml.Linq;

namespace SharedKernel.Versioning;

/// <summary>Verifies that the packed SharedKernel packages work for consumers.</summary>
internal static class PackageConsumption
{
    private const string ConsumeFromCandidate = "ConsumeFromCandidate";
    private static readonly Uri NuGetSource = new(string.Concat("https://api.nuget.org", "/v3/index.json"));

    /// <summary>
    /// Audits the packages that the tool packages in the feed of <paramref name="options" /> carry, installs the tools and runs their commands
    /// with <c>--help</c>, then restores, builds, and runs each sample whose project sets <c>ConsumeFromCandidate</c> to <c>true</c> against the packages, with NativeAOT too when the options ask for it and the project sets <c>IsAotCompatible</c> to <c>true</c>, writing child process output to <paramref name="error" />.
    /// </summary>
    /// <remarks>
    /// The samples are consumed once per framework in <see cref="PackageConsumptionOptions.Frameworks"/>, each in its own workspace and
    /// package cache, with the central package versions that each consumer project of that framework uses.
    /// </remarks>
    /// <exception cref="ArgumentException">The feed contains no packages.</exception>
    /// <exception cref="InvalidOperationException">Consuming the samples failed; the message names the framework.</exception>
    public static async Task Run(ExternalCommands processes, PackageConsumptionOptions options, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var (root, feed, version, aot) = options;
        var packages = Directory.GetFiles(feed, "*.nupkg");
        if (packages.Length == 0)
        {
            throw new ArgumentException("Candidate feed contains no packages.");
        }

        var candidate = new CandidateFeed(feed, version, NuGetSource, UpstreamPackages.Read(root));
        var packageIds = candidate.ReadPackageIds(packages);
        await ToolPackageCheck.Run(root, candidate, packages, processes, error, ct).ConfigureAwait(false);
        var central = XDocument.Load(Path.Combine(root, "Directory.Packages.props"));
        var scratch = Path.Combine(Path.GetTempPath(), "sharedkernel-package-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var framework in options.Frameworks ?? RepositoryFrameworks.Read(root))
            {
                await error.WriteLineAsync(("Consuming the samples as " + framework + ".").AsMemory(), CancellationToken.None).ConfigureAwait(false);
                try
                {
                    await ConsumeSamples(
                        processes, root, candidate, aot, framework, Path.Combine(scratch, framework), packageIds, central, error, ct).ConfigureAwait(false);
                }
                catch (Exception exception) when (!ct.IsCancellationRequested && exception is InvalidOperationException or IOException)
                {
                    throw new InvalidOperationException("Package consumption failed for " + framework + ": " + exception.Message, exception);
                }
            }
        }
        catch
        {
            // WHY: Only a passing run keeps its workspace as evidence; a failed or canceled one holds a package cache per sample.
            await RemoveWorkspace(scratch, error).ConfigureAwait(false);
            throw;
        }

        await output.WriteLineAsync(("Package consumption checks passed. Evidence workspace: " + scratch).AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task RemoveWorkspace(string scratch, TextWriter error)
    {
        try
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await error.WriteLineAsync(("Could not remove the workspace " + scratch + ": " + exception.Message).AsMemory(), CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Adds the properties that every consumer project gets, including its <paramref name="framework" />.</summary>
    public static void AddConsumerProperties(XDocument project, string framework) =>
        project.Root!.Add(new XElement("PropertyGroup", new XElement("TargetFramework", framework),
            new XElement("ImplicitUsings", "enable"), new XElement("Nullable", "enable"),
            new XElement("TreatWarningsAsErrors", "true"), new XElement("NuGetAudit", "true"),
            new XElement("NuGetAuditMode", "all")));

    // WHY: A test project finds its tests by reflection, so only a sample that declares the support is published with NativeAOT.
    private static bool IsAotCompatible(XDocument project) =>
        string.Equals(project.Descendants("IsAotCompatible").LastOrDefault()?.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    private static async Task ConsumeSamples(
        ExternalCommands processes, string root, CandidateFeed feed, bool aot, string framework, string scratch,
        string[] packageIds, XDocument central, TextWriter error, CancellationToken ct)
    {
        var samples = ProjectProperties.FindProjects(root, "samples")
            .Where(static project => string.Equals(ProjectProperties.Read(project, ConsumeFromCandidate)[ConsumeFromCandidate], "true", StringComparison.OrdinalIgnoreCase))
            .Select(static project => Path.GetDirectoryName(project)!);
        foreach (var source in samples)
        {
            var target = Path.Combine(scratch, Path.GetFileName(source));
            Directory.CreateDirectory(target);
            File.Copy(Path.Combine(root, "global.json"), Path.Combine(target, "global.json"));
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var local = Path.GetRelativePath(source, file);
                if (local.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj" or "Generated") || Path.GetFileName(file) == "packages.lock.json")
                {
                    continue;
                }

                var destination = Path.Combine(target, local);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
            }

            var projectPath = Directory.GetFiles(target, "*.csproj").Single();
            var project = XDocument.Load(projectPath);
            AddConsumerProperties(project, framework);
            var external = CentralPackageVersions.Read(central, project);
            var versions = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var reference in project.Descendants("ProjectReference").ToArray())
            {
                var id = Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/'));
                id = "PandaBear." + id;
                reference.ReplaceWith(new XElement("PackageReference", new XAttribute("Include", id)));
                versions[id] = "[" + feed.Version + "]";
            }

            foreach (var reference in project.Descendants("PackageReference"))
            {
                var id = (string)reference.Attribute("Include")!;
                versions.TryAdd(id, external.GetValueOrDefault(id) ?? "[" + feed.Version + "]");
            }

            project.Save(projectPath);
            await File.WriteAllTextAsync(Path.Combine(target, ".editorconfig"), "root = true\n", ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(target, "Directory.Build.props"), "<Project />\n", ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(target, "Directory.Build.targets"), "<Project />\n", ct).ConfigureAwait(false);
            new XDocument(new XElement("Project", new XElement("PropertyGroup", new XElement("ManagePackageVersionsCentrally", "true")),
                new XElement("ItemGroup", versions.Select(pair => new XElement("PackageVersion", new XAttribute("Include", pair.Key), new XAttribute("Version", pair.Value))))))
                .Save(Path.Combine(target, "Directory.Packages.props"));
            await feed.WriteNuGetConfig(target, packageIds).ConfigureAwait(false);
            var config = Path.Combine(target, "NuGet.config");
            var cache = Path.Combine(scratch, "packages-" + Path.GetFileName(source));
            string[][] commands = [
                ["restore", projectPath, "--configfile", config, "--packages", cache, "--no-cache", "--use-lock-file"],
                ["restore", projectPath, "--configfile", config, "--packages", cache, "--locked-mode"],
                ["build", projectPath, "-c", "Release", "--no-restore"],
                ["run", "--project", projectPath, "-c", "Release", "--no-build", "--no-restore"]
            ];
            foreach (var command in commands)
            {
                var commandOutput = await processes.Run("dotnet", command, target, ct).ConfigureAwait(false);
                await error.WriteAsync(commandOutput.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }

            if (aot && IsAotCompatible(project))
            {
                var rid = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
                var native = Path.Combine(target, "native");
                var published = await processes.Run("dotnet", ["publish", projectPath, "-c", "Release", "-r", rid,
                    "-p:PublishAot=true", "--configfile", config, "--packages", cache, "-o", native], target, ct).ConfigureAwait(false);
                await error.WriteAsync(published.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                var ran = await processes.Run(
                    Path.Combine(native, Path.GetFileName(source) + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)), [], target, ct).ConfigureAwait(false);
                await error.WriteAsync(ran.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
