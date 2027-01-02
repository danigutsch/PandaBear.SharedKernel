using System.Globalization;
using System.Text.Json;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// Reads and validates the consumer policy in <c>.config/sharedkernel-repo.json</c>. Errors name the file and the JSON
/// path of the problem.
/// </summary>
public static class ConsumerConfigurationFile
{
    /// <summary>
    /// The configuration path relative to the repository root.
    /// </summary>
    public const string RelativePath = ".config/sharedkernel-repo.json";

    private const int MaxPackageIdLength = 100;
    private const int MaxVersionLength = 128;

    /// <summary>
    /// Reads the configuration under <paramref name="root"/> without following symbolic links.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The file is missing, unreadable, larger than 1 MiB, or not a valid configuration of version 1.
    /// </exception>
    internal static async Task<ConsumerConfiguration> Read(string root, CancellationToken ct)
    {
        string path;
        try
        {
            path = RepositoryPath.Parse(RelativePath).ResolveUnder(Path.GetFullPath(root));
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{RelativePath}: {exception.Message}", exception);
        }

        byte[]? content;
        try
        {
            content = await BoundedReader.ReadFile(path, JsonConfigurationFile.MaxBytes, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidOperationException($"{RelativePath} does not exist.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{RelativePath} cannot be read.", exception);
        }

        if (content is null)
        {
            throw new InvalidOperationException($"{RelativePath} exceeds the 1 MiB configuration size limit.");
        }

        return Parse(content);
    }

    /// <summary>
    /// Parses and validates the bytes of a configuration file, such as one read from a commit, and returns its
    /// <c>lockExemptProjects</c>: the repository-relative project files that keep no <c>packages.lock.json</c>.
    /// </summary>
    /// <param name="content">The file content.</param>
    /// <returns>The listed project paths, or an empty list when the section is absent.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The content is not a valid configuration of version 1.</exception>
    public static IReadOnlyList<string> ParseLockExemptProjects(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Parse(content).LockExemptProjects ?? [];
    }

    /// <summary>
    /// Parses and validates the bytes of a configuration file and returns its lock file policy.
    /// </summary>
    /// <param name="content">The file content.</param>
    /// <returns>The lock-exempt projects and runtime identifier rules, each empty when the section is absent.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The content is not a valid configuration of version 1.</exception>
    public static LockPolicyConfiguration ParseLockPolicy(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var configuration = Parse(content);
        return new LockPolicyConfiguration(configuration.LockExemptProjects ?? [], configuration.LockRuntimeIdentifiers ?? [], configuration.LockRetentionScope ?? []);
    }

    /// <summary>
    /// Parses and validates the bytes of a configuration file, for callers that read it from somewhere other than the
    /// working tree.
    /// </summary>
    /// <exception cref="InvalidOperationException">The content is not a valid configuration of version 1.</exception>
    internal static ConsumerConfiguration Parse(byte[] content)
    {
        var configuration = JsonConfigurationFile.Parse(content, RelativePath, ConsumerConfigurationJsonContext.Default.ConsumerConfiguration);
        if (configuration.Version != 1)
        {
            throw Invalid("$.version must be 1.");
        }

        if (configuration.LicenseExceptions is { } licenseExceptions)
        {
            Validate(licenseExceptions);
        }

        if (configuration.Links is { } links)
        {
            Validate(links);
        }

        if (configuration.Gherkin?.FindError() is { } gherkinError)
        {
            throw Invalid(gherkinError);
        }

        if (configuration.Labels is { } labels)
        {
            LockAndLabelValidation.Validate(labels);
        }

        if (configuration.BranchProtection?.FindError() is { } protectionError)
        {
            throw Invalid(protectionError);
        }

        if (configuration.Baseline?.FindError() is { } baselineError)
        {
            throw Invalid(baselineError);
        }

        if (configuration.LockExemptProjects is { } lockExemptProjects)
        {
            LockAndLabelValidation.ValidateLockExemptProjects(lockExemptProjects);
        }

        if (configuration.LockRetentionScope is { } retentionScope)
        {
            ValidatePatterns(retentionScope, "$.lockRetentionScope");
        }

        if (configuration.LockRuntimeIdentifiers is { } runtimeIdentifiers)
        {
            LockAndLabelValidation.ValidateLockRuntimeIdentifiers(runtimeIdentifiers);
        }

        if (configuration.TargetFrameworks?.FindError() is { } targetFrameworksError)
        {
            throw Invalid(targetFrameworksError);
        }

        if (configuration.References?.FindError() is { } referencesError)
        {
            throw Invalid(referencesError);
        }

        if (configuration.AnalyzerPolicy?.FindError() is { } analyzerPolicyError)
        {
            throw Invalid(analyzerPolicyError);
        }

        return configuration;
    }

    private static void Validate(LinkConfiguration links)
    {
        if (links.Include.Length == 0)
        {
            throw Invalid("$.links.include must name at least one pattern.");
        }

        ValidatePatterns(links.Include, "$.links.include");
        ValidatePatterns(links.Exclude, "$.links.exclude");
    }

    private static void ValidatePatterns(string[] patterns, string path)
    {
        for (var index = 0; index < patterns.Length; index++)
        {
            if (!RepositoryPath.IsValid(patterns[index]))
            {
                throw Invalid(string.Create(CultureInfo.InvariantCulture, $"{path}[{index}] must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments."));
            }
        }
    }

    private static void Validate(LicenseExceptionConfiguration licenseExceptions)
    {
        var approval = licenseExceptions.Approval;
        if (!RepositoryPath.IsValid(approval.File))
        {
            throw Invalid("$.licenseExceptions.approval.file must be a repository-relative path with '/' separators and without empty, '.', or '..' segments.");
        }

        if (approval.Values.Count == 0)
        {
            throw Invalid("$.licenseExceptions.approval.values must name at least one property.");
        }

        foreach (var (name, value) in approval.Values)
        {
            var path = "$.licenseExceptions.approval.values" + Key(name);
            if (name.Length == 0)
            {
                throw Invalid(path + " must name a property.");
            }

            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.True or JsonValueKind.False))
            {
                throw Invalid(path + " must be a string or a boolean.");
            }
        }

        if (licenseExceptions.Packages.Count == 0)
        {
            throw Invalid("$.licenseExceptions.packages must name at least one package.");
        }

        // WHY: Package IDs and versions become pkg:nuget URLs in a GitHub Actions output, so neither may hold a separator.
        HashSet<string> packageIds = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (packageId, version) in licenseExceptions.Packages)
        {
            var path = "$.licenseExceptions.packages" + Key(packageId);
            if (!IsPackageId(packageId))
            {
                throw Invalid(path + " must be a NuGet package ID.");
            }

            if (!packageIds.Add(packageId))
            {
                throw Invalid(path + " repeats a package ID that differs only in case.");
            }

            if (!IsVersion(version))
            {
                throw Invalid(path + " must be a NuGet version.");
            }
        }
    }

    private static bool IsPackageId(string value) =>
        value.Length is > 0 and <= MaxPackageIdLength
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    // A resolved lock file version: release digits and an optional prerelease label, without build metadata.
    private static bool IsVersion(string? value) =>
        value is { Length: > 0 and <= MaxVersionLength }
        && char.IsAsciiDigit(value[0])
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-');

    private static string Key(string name) => "['" + name.Replace("'", "\\'", StringComparison.Ordinal) + "']";

    /// <summary>Creates the exception for an invalid value, naming the configuration file.</summary>
    internal static InvalidOperationException Invalid(string message) => new($"{RelativePath}: {message}");
}
