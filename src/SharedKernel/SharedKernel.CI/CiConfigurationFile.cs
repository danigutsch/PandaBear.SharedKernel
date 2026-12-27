using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.CI;

/// <summary>
/// Reads and validates <c>.config/sharedkernel-ci.json</c>. Errors name the file and the JSON path of the problem.
/// </summary>
public static partial class CiConfigurationFile
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-ci.json";

    /// <summary>The file name that <c>select</c> reserves for the filter of the selected non-test projects.</summary>
    internal const string BuildFilterName = "build";

    /// <summary>Reads the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <exception cref="InvalidOperationException">
    /// The file is missing, unreadable, larger than 1 MiB, or not a valid configuration of version 1.
    /// </exception>
    public static async Task<CiConfiguration> Read(string root, CancellationToken ct)
    {
        var configuration = await JsonConfigurationFile.Read(root, RelativePath, CiConfigurationJsonContext.Default.CiConfiguration, ct).ConfigureAwait(false);
        Validate(configuration);
        return configuration;
    }

    private static void Validate(CiConfiguration configuration)
    {
        if (configuration.Version != 1)
        {
            throw Invalid("$.version must be 1.");
        }

        if (!RepositoryPath.IsValid(configuration.Solution) || !configuration.Solution.EndsWith(".slnx", StringComparison.Ordinal))
        {
            throw Invalid("$.solution must be a repository-relative .slnx path with '/' separators and without empty, '.', or '..' segments.");
        }

        var selection = configuration.Selection;
        ValidateSelectionPatterns(selection);
        ValidateProjects(selection.AlwaysSelected, "$.selection.alwaysSelected", new Dictionary<string, string>(StringComparer.Ordinal));
        ValidateTestPaths(selection.TestPaths ?? []);

        var targets = new HashSet<string>(StringComparer.Ordinal);
        var openApi = configuration.OpenApi ?? [];
        for (var index = 0; index < openApi.Count; index++)
        {
            var target = openApi[index];
            var path = "$.openApi[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (target is null)
            {
                throw Invalid(path + " must be an object.");
            }

            if (!IsName(target.Name))
            {
                throw Invalid(path + ".name must be lowercase letters and digits in words separated by '-'.");
            }

            if (!targets.Add(target.Name))
            {
                throw Invalid(path + ".name repeats the OpenAPI target " + target.Name + ".");
            }

            if (!RepositoryPath.IsValid(target.Project))
            {
                throw Invalid(path + ".project must be a repository-relative project path with '/' separators and without empty, '.', or '..' segments.");
            }

            // WHY: The property reaches dotnet build as -p:<name>=true, so it cannot carry another property or a switch.
            ValidateProperty(target.GenerateProperty, path + ".generateProperty");
            ValidateProperty(target.RefreshProperty, path + ".refreshProperty");
            ValidatePreservedEnvironment(target.PreserveEnvironment ?? [], path + ".preserveEnvironment");
        }

        if (configuration.Slices.Count == 0)
        {
            throw Invalid("$.slices must name at least one slice.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < configuration.Slices.Count; index++)
        {
            var slice = configuration.Slices[index];
            var path = "$.slices[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (slice is null)
            {
                throw Invalid(path + " must be an object.");
            }

            if (!IsSliceName(slice.Name))
            {
                throw Invalid(path + ".name must be lowercase letters and digits in words separated by '-', and not 'build'.");
            }

            if (!names.Add(slice.Name))
            {
                throw Invalid(path + ".name repeats the slice " + slice.Name + ".");
            }

            if (slice.Projects.Count == 0 && slice.Name != configuration.DefaultSlice)
            {
                throw Invalid(path + ".projects must name at least one test project unless the slice is the default slice.");
            }

            ValidateSliceProjects(slice, path, owners, configuration.DefaultSlice);
            var sliceTargets = slice.OpenApi ?? [];
            for (var target = 0; target < sliceTargets.Count; target++)
            {
                if (!targets.Contains(sliceTargets[target] ?? string.Empty))
                {
                    throw Invalid(path + ".openApi[" + target.ToString(CultureInfo.InvariantCulture) + "] names " + sliceTargets[target] + ", which $.openApi does not define.");
                }
            }

            if (sliceTargets.Distinct(StringComparer.Ordinal).Count() != sliceTargets.Count)
            {
                throw Invalid(path + ".openApi repeats a target.");
            }

            if (slice.Playwright is { } playwright)
            {
                if (!slice.Projects.Contains(playwright.Project, StringComparer.Ordinal))
                {
                    throw Invalid(path + ".playwright.project must name a test project that the slice lists.");
                }

                if (playwright.Browsers.Count == 0)
                {
                    throw Invalid(path + ".playwright.browsers must name at least one browser.");
                }

                for (var browser = 0; browser < playwright.Browsers.Count; browser++)
                {
                    // WHY: Browsers follow the install command, so a value that starts with '-' would be an option.
                    if (!Browser().IsMatch(playwright.Browsers[browser] ?? string.Empty))
                    {
                        throw Invalid(path + ".playwright.browsers[" + browser.ToString(CultureInfo.InvariantCulture)
                            + "] must be lowercase letters, digits, and '-', starting with a letter.");
                    }
                }
            }
        }

        // WHY: A service is checked after every slice, because a later slice can list the project as a test project.
        ValidateServices(configuration.Slices, owners);
        ValidateRunnerSliceNames(configuration.Slices);
        if (configuration.DefaultSlice is { } defaultSlice && !names.Contains(defaultSlice))
        {
            throw Invalid("$.defaultSlice must name a slice in $.slices.");
        }

        if (configuration.Coverage is { } coverage)
        {
            ValidateCoverage(coverage);
        }

        if (configuration.Mutation is { } mutation)
        {
            ValidateMutation(mutation);
        }

        if (configuration.QualityBuild is { } qualityBuild)
        {
            if (string.IsNullOrWhiteSpace(qualityBuild.GovernedPackageIdPrefix))
            {
                throw Invalid("$.qualityBuild.governedPackageIdPrefix must not be blank.");
            }

            ValidateProjects(qualityBuild.Projects, "$.qualityBuild.projects", new Dictionary<string, string>(StringComparer.Ordinal));
        }
    }

    private static void ValidateService(
        ServiceConfiguration service, string path, string slice, Dictionary<string, string> testProjects, Dictionary<string, string> handedVariables)
    {
        if (!RepositoryPath.IsValid(service.Project))
        {
            throw Invalid(path + ".project must be a repository-relative project path with '/' separators and without empty, '.', or '..' segments.");
        }

        if (testProjects.TryGetValue(service.Project, out var owner))
        {
            throw Invalid(path + ".project names " + service.Project + ", which slice " + owner + " lists as a test project; a service is not a test project.");
        }

        ValidateVariable(service.ReadyFileVariable, path + ".readyFileVariable");
        if (service.ValueVariables.Count == 0)
        {
            throw Invalid(path + ".valueVariables must name at least one variable.");
        }

        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < service.ValueVariables.Count; index++)
        {
            var variable = service.ValueVariables[index];
            var variablePath = path + ".valueVariables[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            ValidateVariable(variable ?? string.Empty, variablePath);
            if (string.Equals(variable, service.ReadyFileVariable, StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid(variablePath + " repeats readyFileVariable " + service.ReadyFileVariable + ".");
            }

            if (!own.Add(variable!))
            {
                throw Invalid(variablePath + " repeats " + variable + ".");
            }

            if (!handedVariables.TryAdd(variable!, slice))
            {
                throw Invalid(variablePath + " repeats " + variable + ", which the service of slice " + handedVariables[variable!] + " already hands to its tests.");
            }
        }

        if (service.ProjectVariables is { } requirements)
        {
            var projects = testProjects.Where(entry => entry.Value == slice).Select(static entry => entry.Key);
            if (!requirements.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(projects))
            {
                throw Invalid(path + ".projectVariables must cover exactly the test projects of its slice.");
            }

            foreach (var (project, variables) in requirements)
            {
                if (variables is null || variables.Count == 0 || variables.Any(variable => !service.ValueVariables.Contains(variable, StringComparer.Ordinal))
                    || variables.Distinct(StringComparer.Ordinal).Count() != variables.Count)
                {
                    throw Invalid(path + ".projectVariables for " + project + " must name distinct declared valueVariables.");
                }
            }
        }

        ValidateTimeout(service.ReadyTimeoutSeconds, path + ".readyTimeoutSeconds");
        ValidateTimeout(service.StopTimeoutSeconds, path + ".stopTimeoutSeconds");
    }

    private static void ValidateVariable(string name, string path)
    {
        if (!Identifier().IsMatch(name))
        {
            throw Invalid(path + " must be an environment variable name: letters, digits, and '_', not starting with a digit.");
        }

        if (ProcessEnvironment.IsForgeTokenVariable(name))
        {
            throw Invalid(path + " names " + name + ", a forge token variable that the tool removes from the service's environment; use another name.");
        }
    }

    private static void ValidateTimeout(int seconds, string path)
    {
        if (seconds is < 1 or > ServiceConfiguration.MaxTimeoutSeconds)
        {
            throw Invalid(path + " must be from 1 to " + ServiceConfiguration.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture) + ".");
        }
    }

    private static void ValidateMutation(MutationConfiguration mutation)
    {
        // WHY: The version reaches dotnet tool install as --version <value> and names the scratch tool directory.
        if (!ExactVersion().IsMatch(mutation.StrykerVersion))
        {
            throw Invalid("$.mutation.strykerVersion must be an exact NuGet version, such as 4.15.0.");
        }

        if (mutation.ConfigFiles.Count == 0)
        {
            throw Invalid("$.mutation.configFiles must name at least one Stryker config file.");
        }

        var configFiles = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < mutation.ConfigFiles.Count; index++)
        {
            var path = "$.mutation.configFiles[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            var configFile = mutation.ConfigFiles[index];
            if (configFile is null || !RepositoryPath.IsValid(configFile))
            {
                throw Invalid(path + " must be a repository-relative file path with '/' separators and without empty, '.', or '..' segments.");
            }

            if (!configFiles.Add(configFile))
            {
                throw Invalid(path + " repeats " + configFile + ".");
            }
        }

        ValidateMutationGate(mutation, configFiles);
    }

    private static void ValidateMutationGate(MutationConfiguration mutation, HashSet<string> configFiles)
    {
        if (mutation.ShardSourceLines is < 1)
        {
            throw Invalid("$.mutation.shardSourceLines must be at least 1.");
        }

        foreach (var (configFile, minimum) in mutation.MinimumScores ?? new Dictionary<string, decimal>())
        {
            if (!configFiles.Contains(configFile))
            {
                throw Invalid("$.mutation.minimumScores names " + configFile + ", which is not in $.mutation.configFiles.");
            }

            if (minimum is < 0 or > 100)
            {
                throw Invalid("$.mutation.minimumScores." + configFile + " must be from 0 to 100.");
            }
        }

        if (mutation.Exemptions is { } exemptions && !RepositoryPath.IsValid(exemptions))
        {
            throw Invalid("$.mutation.exemptions must be a repository-relative file path with '/' separators and without empty, '.', or '..' segments.");
        }
    }

    private static void ValidateCoverage(CoverageConfiguration coverage)
    {
        if (coverage.ThresholdPercent is < 0 or > 100)
        {
            throw Invalid("$.coverage.thresholdPercent must be from 0 to 100.");
        }

        if (coverage.Include.Count == 0)
        {
            throw Invalid("$.coverage.include must name at least one pattern.");
        }

        ValidatePatterns(coverage.Include, "$.coverage.include");
        ValidatePatterns(coverage.Exclude, "$.coverage.exclude");
        if (coverage.SymbolDirectories.Count == 0)
        {
            throw Invalid("$.coverage.symbolDirectories must name at least one directory.");
        }

        for (var index = 0; index < coverage.SymbolDirectories.Count; index++)
        {
            if (!RepositoryPath.IsValid(coverage.SymbolDirectories[index]))
            {
                throw Invalid("$.coverage.symbolDirectories[" + index.ToString(CultureInfo.InvariantCulture)
                    + "] must be a repository-relative directory with '/' separators and without empty, '.', or '..' segments.");
            }
        }

        if (coverage.Ownership is { } ownership)
        {
            ValidateOwnership(ownership);
        }
    }

    private static void ValidateOwnership(CoverageOwnership ownership)
    {
        ValidatePatterns(ownership.NonOwners ?? [], "$.coverage.ownership.nonOwners");
        var owners = ownership.Owners ?? [];
        for (var index = 0; index < owners.Count; index++)
        {
            var path = "$.coverage.ownership.owners[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            var owner = owners[index] ?? throw Invalid(path + " must be an object.");
            if (string.IsNullOrWhiteSpace(owner.Tests))
            {
                throw Invalid(path + ".tests must name a test project.");
            }

            if (owner.Covers is null || owner.Covers.Count == 0)
            {
                throw Invalid(path + ".covers must name at least one pattern.");
            }

            ValidatePatterns(owner.Covers, path + ".covers");
        }
    }

    private static void ValidateSelectionPatterns(SelectionConfiguration selection)
    {
        ValidatePatterns(selection.FullValidation, "$.selection.fullValidation");
        ValidatePatterns(selection.FullBuild ?? [], "$.selection.fullBuild");
        ValidatePatterns(selection.Documentation, "$.selection.documentation");
    }

    private static void ValidateTestPaths(IReadOnlyList<TestPathRule> rules)
    {
        for (var index = 0; index < rules.Count; index++)
        {
            var rule = rules[index];
            var path = "$.selection.testPaths[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            if (rule is null)
            {
                throw Invalid(path + " must be an object.");
            }

            if (rule.Paths.Count == 0)
            {
                throw Invalid(path + ".paths must name at least one pattern.");
            }

            ValidatePatterns(rule.Paths, path + ".paths");
            if (rule.Tests.Count == 0)
            {
                throw Invalid(path + ".tests must name at least one test project.");
            }

            ValidateProjects(rule.Tests, path + ".tests", new Dictionary<string, string>(StringComparer.Ordinal));
        }
    }

    private static void ValidatePatterns(IReadOnlyList<string> values, string path)
    {
        for (var index = 0; index < values.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(values[index]) || values[index].Contains('\\', StringComparison.Ordinal))
            {
                throw Invalid(path + "[" + index.ToString(CultureInfo.InvariantCulture) + "] must be a non-empty value with '/' separators.");
            }
        }
    }

    private static void ValidateServices(IReadOnlyList<SliceConfiguration> slices, Dictionary<string, string> owners)
    {
        var handedVariables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < slices.Count; index++)
        {
            if (slices[index].Service is { } service)
            {
                ValidateService(service, "$.slices[" + index.ToString(CultureInfo.InvariantCulture) + "].service", slices[index].Name, owners, handedVariables);
            }
        }
    }

    /// <summary>Refuses a slice whose name a job or an evidence directory of a slice with a runner also carries.</summary>
    private static void ValidateRunnerSliceNames(IReadOnlyList<SliceConfiguration> slices)
    {
        // WHY: The workflow names the shards of a slice <slice>-<index> and its evidence <slice>-evidence, and the logs of a slice with a runner
        // are told from the others by those names.
        foreach (var runnerSlice in slices.Where(static slice => slice.Runner is not null).Select(static slice => slice.Name))
        {
            for (var index = 0; index < slices.Count; index++)
            {
                var rest = slices[index].Name.StartsWith(runnerSlice + "-", StringComparison.Ordinal) ? slices[index].Name[(runnerSlice.Length + 1)..] : null;
                rest = rest is not null && rest.EndsWith("evidence", StringComparison.Ordinal) ? rest[..^"evidence".Length].TrimEnd('-') : rest;
                if (rest is not null && rest.All(char.IsAsciiDigit))
                {
                    throw Invalid("$.slices[" + index.ToString(CultureInfo.InvariantCulture) + "].name must not be " + runnerSlice
                        + " followed by '-<digits>' or '-evidence', because slice " + runnerSlice + " has a runner and its jobs and evidence carry such names.");
                }
            }
        }
    }

    private static void ValidateSliceProjects(SliceConfiguration slice, string path, Dictionary<string, string> owners, string? defaultSlice)
    {
        if (slice.Runner is { } runner && !RunnerLabel().IsMatch(runner))
        {
            throw Invalid(path + ".runner must be a runner label of letters, digits, '.', '_', and '-'.");
        }

        if (slice.Runner is not null && slice.Name == defaultSlice)
        {
            throw Invalid(path + ".runner must not be set on the default slice.");
        }

        // WHY: The variables of a service are checked against the test projects that its slice owns, and such a slice owns none.
        if (slice.Runner is not null && slice.Service is not null)
        {
            throw Invalid(path + ".service must not be set on a slice with a runner.");
        }

        // WHY: A slice with a runner repeats test projects, so it takes none of them away from the slice that owns it.
        ValidateProjects(slice.Projects, path + ".projects", slice.Runner is null ? owners : [], slice.Name);
        if (slice.ShardSeconds is < 1)
        {
            throw Invalid(path + ".shardSeconds must be a positive number of seconds.");
        }
    }

    private static void ValidateProjects(IReadOnlyList<string> projects, string path, Dictionary<string, string> owners, string? slice = null)
    {
        for (var index = 0; index < projects.Count; index++)
        {
            var itemPath = path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            var project = projects[index];
            if (project is null || !RepositoryPath.IsValid(project))
            {
                throw Invalid(itemPath + " must be a repository-relative project path with '/' separators and without empty, '.', or '..' segments.");
            }

            if (!owners.TryAdd(project, slice ?? string.Empty))
            {
                throw Invalid(slice is null
                    ? itemPath + " repeats " + project + "."
                    : itemPath + " names " + project + ", which slice " + owners[project] + " already lists; a test project belongs to one slice.");
            }
        }
    }

    /// <summary>Reports whether <paramref name="name"/> is a valid slice name.</summary>
    public static bool IsSliceName(string name) => IsName(name) && name != BuildFilterName;

    /// <summary>Reports whether <paramref name="name"/> is lowercase letters and digits in words separated by <c>-</c>.</summary>
    public static bool IsName(string name) => SliceName().IsMatch(name);

    /// <summary>Reports whether <paramref name="browser"/> is a Playwright browser name: lowercase letters, digits, and <c>-</c>, starting with a letter.</summary>
    public static bool IsBrowser(string browser) => Browser().IsMatch(browser);

    private static void ValidatePreservedEnvironment(IReadOnlyList<string> names, string path)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < names.Count; index++)
        {
            if (names[index] is null || !Identifier().IsMatch(names[index]))
            {
                throw Invalid(path + "[" + index.ToString(CultureInfo.InvariantCulture) + "] must be an environment variable name.");
            }

            // WHY: The minimal environment exists to keep credentials out of the build, so a list cannot bring them back.
            if (CredentialName().IsMatch(names[index]))
            {
                throw Invalid(path + "[" + index.ToString(CultureInfo.InvariantCulture) + "] must not name a credential variable.");
            }

            // WHY: A loader or startup hook runs code in the build, which the minimal environment also keeps out.
            if (LoaderName().IsMatch(names[index]))
            {
                throw Invalid(path + "[" + index.ToString(CultureInfo.InvariantCulture) + "] must not name a loader or runtime-hook variable.");
            }

            // WHY: The project's OpenApiGenerationEnvironment property selects the host environment; the parent environment cannot.
            if (HostEnvironmentSelector().IsMatch(names[index]))
            {
                throw Invalid(path + "[" + index.ToString(CultureInfo.InvariantCulture)
                    + "] must not name a variable that selects the host environment; the build takes it from the OpenApiGenerationEnvironment MSBuild property.");
            }

            if (!seen.Add(names[index]))
            {
                throw Invalid(path + " repeats " + names[index] + ".");
            }
        }
    }

    private static void ValidateProperty(string value, string path)
    {
        if (!Identifier().IsMatch(value))
        {
            throw Invalid(path + " must be an MSBuild property name.");
        }
    }

    /// <summary>Creates the error for a value at a JSON path of the file.</summary>
    internal static InvalidOperationException Invalid(string message) => new($"{RelativePath}: {message}");

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex SliceName();

    [GeneratedRegex(@"\A[A-Za-z0-9._-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex RunnerLabel();

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Browser();

    [GeneratedRegex("TOKEN|SECRET|PASS|AUTH|KEY|CREDENTIAL|PRIVATE|CERT|CONNECTION|SAS|SIGNATURE", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex CredentialName();

    [GeneratedRegex(@"\A(?:LD_|DYLD_|DOTNET_STARTUP_HOOKS\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex LoaderName();

    // The two host environment variables and the MSBuild property that an environment variable of the same name would set.
    [GeneratedRegex(@"\A(?:(?:ASPNETCORE|DOTNET)_ENVIRONMENT|OpenApiGenerationEnvironment)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex HostEnvironmentSelector();

    // An MSBuild property name and an environment variable name share this shape.
    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExactVersion();
}
