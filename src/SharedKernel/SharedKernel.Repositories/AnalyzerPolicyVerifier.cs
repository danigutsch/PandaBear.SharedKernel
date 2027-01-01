using System.IO.Enumeration;
using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.Repositories;

/// <summary>
/// Verifies that nothing in a repository's tracked files hides the analyzer rules it protects in ways that the compiler
/// still honours. A rule that carries the <c>NotConfigurable</c> tag already ignores <c>NoWarn</c>, rule sets, severity
/// settings of <c>.editorconfig</c> and global config files, and <c>#pragma warning</c>. This check covers what the tag does
/// not stop: a <c>SuppressMessage</c> attribute, analyzers that do not run or whose package assets are excluded, a catalog
/// that an analyzer needs but a project does not receive, and source that the analyzers skip as generated.
/// </summary>
public static class AnalyzerPolicyVerifier
{
    /// <summary>
    /// The largest source or MSBuild file, in bytes, that the check reads.
    /// </summary>
    internal const int MaxFileBytes = 4 * 1024 * 1024;

    private static readonly string[] AnalyzerSwitches = ["RunAnalyzers", "RunAnalyzersDuringBuild", "RunAnalyzersDuringLiveAnalysis"];

    /// <summary>
    /// Checks the tracked files against the <c>analyzerPolicy</c> section of the consumer configuration under
    /// <paramref name="rootPath"/>.
    /// </summary>
    /// <param name="rootPath">The repository root.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>The findings, or none when no file hides a protected rule.</returns>
    /// <exception cref="ArgumentException"><paramref name="rootPath"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="InvalidOperationException">The consumer configuration is invalid or has no analyzerPolicy section, or Git cannot list the index.</exception>
    /// <exception cref="TimeoutException">Git does not list the index in time.</exception>
    public static async Task<IReadOnlyList<VerificationIssue>> Verify(string rootPath, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);
        var configuration = await ConsumerConfigurationFile.Read(rootPath, ct).ConfigureAwait(false);
        var policy = configuration.AnalyzerPolicy
            ?? throw new InvalidOperationException($"{ConsumerConfigurationFile.RelativePath} has no analyzerPolicy section.");
        return await Verify(rootPath, policy, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Reports, in ordinal path order, each tracked MSBuild file that turns an analyzer switch off or makes it conditional,
    /// excludes or removes the assets of an analyzer package, removes a catalog from the additional files, or leaves a
    /// project without a required catalog; each tracked <c>.editorconfig</c> or global config file that sets
    /// <c>generated_code = true</c> outside an allowed section or lowers a protected rule without an exception; and each tracked C# file matching <c>sources</c> that is named or marked as generated, or has a
    /// <c>SuppressMessage</c> attribute for a protected rule or with a check ID that is not a string literal.
    /// </summary>
    internal static async Task<IReadOnlyList<VerificationIssue>> Verify(string rootPath, AnalyzerPolicyConfiguration policy, CancellationToken ct)
    {
        var root = Path.GetFullPath(rootPath);
        var tracked = await GitTrackedFiles.Read(root, ["."], ct).ConfigureAwait(false);
        var msbuild = tracked.Where(IsMsBuildFile).Order(StringComparer.Ordinal).ToArray();
        var files = await MsBuildFileSet.Read(root, msbuild, ct).ConfigureAwait(false);
        List<VerificationIssue> issues = [];
        foreach (var path in msbuild)
        {
            if (files.Find(path, out var failure) is not { } project)
            {
                issues.Add(new VerificationIssue(path, failure ?? "Cannot be read."));
                continue;
            }

            foreach (var element in project.DescendantsAndSelf())
            {
                CheckMsBuildElement(path, element, policy, issues);
            }
        }

        CheckCatalogs(tracked, files, policy, issues);
        await AnalyzerPolicyTextChecks.CheckConfigFiles(root, tracked, policy, issues, ct).ConfigureAwait(false);
        await AnalyzerPolicyTextChecks.CheckSources(root, tracked, policy, issues, ct).ConfigureAwait(false);
        return issues;
    }

    private static void CheckMsBuildElement(string path, XElement element, AnalyzerPolicyConfiguration policy, List<VerificationIssue> issues)
    {
        var name = element.Name.LocalName;
        if (AnalyzerSwitches.Contains(name, StringComparer.Ordinal) && !string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(Issue(path, element, $"{name} is '{element.Value.Trim()}'. Analyzers must run in every build; remove the property or set it to true."));
        }

        if (name is "NoWarn" or "WarningsNotAsErrors"
            && AnalyzerPolicyTextChecks.DiagnosticId().Matches(element.Value).Select(static id => id.Value).Where(policy.Protects).ToArray() is { Length: > 0 } hidden)
        {
            issues.Add(Issue(path, element, $"{name} lowers a protected rule ({string.Join(", ", hidden)}). Fix the code or teach the rule the legitimate shape."));
        }

        if (name == "Analyzer" && element.Attribute("Remove")?.Value is { } removed && RemovesAnalyzer(removed, policy))
        {
            issues.Add(Issue(path, element, $"Analyzer Remove=\"{removed}\" drops an analyzer assembly of a protected analyzer package."));
        }

        if (name == "AdditionalFiles" && element.Attribute("Remove")?.Value is { } removedFile
            && (policy.Catalogs ?? []).Any(catalog => Mentions(removedFile, catalog.FileName) || removedFile.Contains('*', StringComparison.Ordinal)))
        {
            issues.Add(Issue(path, element, $"AdditionalFiles Remove=\"{removedFile}\" removes an analyzer catalog from the compilation."));
        }

        if (name == "PackageReference" && policy.AnalyzerPackages is { } packages)
        {
            CheckPackageReference(path, element, packages, issues);
        }
    }

    private static void CheckPackageReference(string path, XElement reference, string[] packages, List<VerificationIssue> issues)
    {
        var identity = (reference.Attribute("Include") ?? reference.Attribute("Update") ?? reference.Attribute("Remove"))?.Value;
        if (identity is null || !packages.Contains(identity, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        if (reference.Attribute("Remove") is not null)
        {
            issues.Add(Issue(path, reference, $"PackageReference Remove=\"{identity}\" drops a protected analyzer package."));
        }

        var exclude = Setting(reference, "ExcludeAssets");
        if (exclude is not null && SplitAssets(exclude).Any(static asset => asset is "all" or "analyzers" or "build" or "buildtransitive" || asset.StartsWith("$(", StringComparison.Ordinal)))
        {
            issues.Add(Issue(path, reference, $"PackageReference '{identity}' excludes assets ({exclude}) that carry or load its analyzers."));
        }

        var include = Setting(reference, "IncludeAssets");
        if (include is not null && !SplitAssets(include).Any(static asset => asset is "all" or "analyzers"))
        {
            issues.Add(Issue(path, reference, $"PackageReference '{identity}' includes only {include}, which leaves out its analyzers."));
        }
    }

    private static void CheckCatalogs(IReadOnlyList<string> tracked, MsBuildFileSet files, AnalyzerPolicyConfiguration policy, List<VerificationIssue> issues)
    {
        foreach (var catalog in policy.Catalogs ?? [])
        {
            if (!tracked.Any(path => string.Equals(Path.GetFileName(path), catalog.FileName, StringComparison.Ordinal)))
            {
                issues.Add(new VerificationIssue(ConsumerConfigurationFile.RelativePath, $"No tracked file is called {catalog.FileName}, so the analyzers have no catalog."));
                continue;
            }

            foreach (var project in tracked.Where(path => path.EndsWith("proj", StringComparison.Ordinal) && catalog.Projects.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, path, ignoreCase: false))).Order(StringComparer.Ordinal))
            {
                if (!Receives(project, catalog.FileName, files))
                {
                    issues.Add(new VerificationIssue(project, $"The project does not receive {catalog.FileName} through an AdditionalFiles item of the project or a Directory.Build.props or Directory.Build.targets above it."));
                }
            }
        }
    }

    private static bool Receives(string project, string fileName, MsBuildFileSet files)
    {
        List<string> candidates = [project];
        var directory = project.Contains('/', StringComparison.Ordinal) ? project[..project.LastIndexOf('/', StringComparison.Ordinal)] : string.Empty;
        while (true)
        {
            foreach (var name in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                candidates.Add(directory.Length == 0 ? name : directory + "/" + name);
            }

            if (directory.Length == 0)
            {
                break;
            }

            directory = directory.Contains('/', StringComparison.Ordinal) ? directory[..directory.LastIndexOf('/', StringComparison.Ordinal)] : string.Empty;
        }

        return candidates.Any(candidate => files.Find(candidate, out _) is { } root
            && root.Descendants().Any(element => element.Name.LocalName == "AdditionalFiles"
                && (element.Attribute("Include") ?? element.Attribute("Update"))?.Value is { } value
                && Mentions(value, fileName)));
    }

    private static bool RemovesAnalyzer(string removed, AnalyzerPolicyConfiguration policy) =>
        removed.Contains("@(", StringComparison.Ordinal)
        || removed.Contains('*', StringComparison.Ordinal)
        || (policy.AnalyzerPackages ?? []).Any(package => removed.Contains(package, StringComparison.OrdinalIgnoreCase));

    private static bool Mentions(string value, string fileName) =>
        value.Split(';').Any(part => string.Equals(Path.GetFileName(part.Trim().Replace('\\', '/')), fileName, StringComparison.OrdinalIgnoreCase));

    private static string? Setting(XElement reference, string name) =>
        reference.Attribute(name)?.Value ?? reference.Element(name)?.Value;

    private static IEnumerable<string> SplitAssets(string value) =>
        value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(static asset => asset.ToLowerInvariant());

    private static VerificationIssue Issue(string path, XElement element, string message) =>
        new(path, $"Line {((IXmlLineInfo)element).LineNumber}: {message}");

    private static bool IsMsBuildFile(string path) =>
        path.EndsWith(".props", StringComparison.Ordinal)
        || path.EndsWith(".targets", StringComparison.Ordinal)
        || Path.GetExtension(path).EndsWith("proj", StringComparison.Ordinal);
}
