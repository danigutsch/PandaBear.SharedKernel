using System.CommandLine;
using SharedKernel.CI;
using SharedKernel.CommandLine;
using SharedKernel.Forge;
using SharedKernel.Repositories;
using SharedKernel.Repositories.GitHub;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Builds the commands for dependency metadata.</summary>
internal static class DependencyCommands
{
    /// <summary>Creates <c>dependency</c>.</summary>
    public static Command CreateDependencyCommand(RepoConfigCommandLine environment, RootOption root)
    {
        Option<string> sha = new("--sha")
        {
            Required = true,
            Description = "Exact reviewed commit SHA."
        };
        Option<string> reference = new("--ref")
        {
            Required = true,
            Description = "Reviewed Git reference."
        };
        Option<string> job = new("--job")
        {
            Required = true,
            Description = "External workflow run ID."
        };
        Option<string> correlator = new("--correlator")
        {
            Required = true,
            Description = "Stable dependency snapshot stream identifier."
        };
        Option<string> destination = new("--output")
        {
            Required = true,
            Description = "New snapshot JSON file within the reviewed repository."
        };
        Command snapshot = new("snapshot", "Generate a complete committed NuGet lockfile snapshot without restoring packages.")
        {
            root, sha, reference, job, correlator, destination
        };
        CommandExecution.SetGuardedAction(snapshot, async (parseResult, output, error, ct) => await WriteDependencySnapshot(
            new DependencySnapshotOptions(
                root.GetExistingDirectory(parseResult),
                parseResult.GetRequiredValue(sha),
                parseResult.GetRequiredValue(reference),
                parseResult.GetRequiredValue(job),
                parseResult.GetRequiredValue(correlator),
                parseResult.GetRequiredValue(destination)),
            output,
            error,
            ct).ConfigureAwait(false));
        return new Command("dependency", "Generate, submit, and verify repository dependency metadata.")
        {
            snapshot,
            CreateRestoreGraphComparisonCommand(root),
            CreateNuGetUpgradeTrialCommand(root),
            CreatePinInspectionCommand(root),
            CreateDependencySubmitCommand(environment, root),
            CreateVerifyLicenseExceptionsCommand(root),
        };
    }

    private static Command CreatePinInspectionCommand(RootOption root)
    {
        Option<string> package = new("--package")
        {
            Required = true,
            Description = "NuGet package ID to inspect."
        };
        Command command = new("inspect-pin", "Report the requested and resolved paths for a selected NuGet package.")
        {
            root, package,
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await NuGetPinInspection.Run(
            root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(package), output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateRestoreGraphComparisonCommand(RootOption root)
    {
        var candidate = CreatePathOption("--candidate", "Candidate Git checkout. Relative to the baseline root.");
        candidate.Required = true;
        var destination = CreatePathOption("--output", "New comparison JSON file within the baseline checkout.");
        destination.Required = true;
        var baselineVerification = new Option<string?>("--baseline-verification") { Description = "Optional CI manifest in the baseline checkout." };
        var candidateVerification = new Option<string?>("--candidate-verification") { Description = "Optional CI manifest in the candidate checkout." };
        Command command = new("compare-restore", "Compare the selected package graphs of two restored checkouts.")
        {
            root, candidate, destination, baselineVerification, candidateVerification,
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await NuGetRestoreGraphComparison.Run(
            new NuGetRestoreGraphComparisonOptions(
                root.GetExistingDirectory(parseResult),
                parseResult.GetRequiredValue(candidate),
                parseResult.GetRequiredValue(destination),
                parseResult.GetValue(baselineVerification),
                parseResult.GetValue(candidateVerification)),
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateNuGetUpgradeTrialCommand(RootOption root)
    {
        var plan = CreatePathOption("--plan", "New patch path, with a JSON receipt at that path plus .json. Relative to the root.");
        plan.Required = true;
        Option<string> props = new("--props")
        {
            Description = "Central .props file owning the selected declarations. Relative to the root.",
            DefaultValueFactory = _ => "Directory.Packages.props",
        };
        Option<string?> remove = new("--remove-pin") { Description = "Package ID of the transitive declaration to remove." };
        Option<string[]> updates = new("--update") { Description = "Exact central update in package@version form. Repeat for a family." };
        Option<bool> propose = new("--propose") { Description = "Ask the SDK to update direct owners of the selected pin." };
        Option<string[]> coordinate = new("--coordinate") { Description = "Include an additional direct package in the pin or audit proposal. Repeat for a family." };
        Option<string[]> sources = new("--copy-local-source") { Description = "Relative local source whose package archives are needed in the trial. Repeat as needed." };
        Option<bool> vulnerable = new("--vulnerable") { Description = "Find a minimum verified upgrade for known advisories." };
        Option<bool> build = new("--build") { Description = "Validate the candidate with the Release solution build." };
        Option<bool> test = new("--test") { Description = "Build and test the candidate solution in Release." };
        Command command = new("trial-upgrade", "Trial a NuGet upgrade and produce a reviewable props and lockfile patch.")
        {
            root, plan, props, remove, updates, propose, coordinate, sources, vulnerable, build, test,
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await NuGetUpgradeTrial.Run(
            new NuGetUpgradeTrialOptions(
                root.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(plan), parseResult.GetRequiredValue(props),
                parseResult.GetValue(remove), parseResult.GetValue(updates) ?? [], parseResult.GetValue(vulnerable),
                parseResult.GetValue(sources) ?? [], parseResult.GetValue(build), parseResult.GetValue(test))
            {
                ProposePinUpdates = parseResult.GetValue(propose),
                CoordinatedPackages = parseResult.GetValue(coordinate) ?? [],
            },
            output, error, ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateDependencySubmitCommand(RepoConfigCommandLine environment, RootOption root)
    {
        var snapshot = CreatePathOption("--snapshot", "Dependency snapshot JSON file. Relative to the root.");
        snapshot.Required = true;
        RepositoryOption repository = new("GitHub repository that receives the snapshot.")
        {
            Required = true,
        };
        Option<bool> force = new("--force")
        {
            Description = "Submit the snapshot instead of previewing it. Validation still applies."
        };
        Command command = new("submit", "Submit a dependency snapshot to the GitHub dependency graph. Previews unless --force is given.")
        {
            snapshot, repository, force, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, _, ct) => await SubmitDependencySnapshot(
            new DependencySubmitOptions(
                root.GetExistingDirectory(parseResult),
                parseResult.GetRequiredValue(snapshot),
                parseResult.GetRequiredValue(repository),
                parseResult.GetValue(force)),
            environment.HttpClient,
            output,
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateVerifyLicenseExceptionsCommand(RootOption root)
    {
        var githubOutput = CreatePathOption("--github-output", "GitHub Actions output file that receives packages, the approved package URLs. Relative to the root.");
        Command command = new("verify-license-exceptions", "Verify that the configured license exceptions match their approval and the locked package versions.")
        {
            githubOutput, root
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, output, error, ct) => await VerifyLicenseExceptions(
            root.GetExistingDirectory(parseResult),
            parseResult.GetValue(githubOutput),
            output,
            error,
            ct).ConfigureAwait(false));
        return command;
    }

    private static FileOption CreatePathOption(string name, string description) => new(name, workingDirectory: null) { Description = description };

    /// <summary>Writes the dependency snapshot and returns 0, or reports why it cannot and returns 1.</summary>
    private static async Task<int> WriteDependencySnapshot(DependencySnapshotOptions options, TextWriter output, TextWriter error, CancellationToken ct)
    {
        if (!await GitHubDependencySnapshot.TryWrite(options, ct).ConfigureAwait(false))
        {
            await error.WriteLineAsync("dependency snapshot: Invalid arguments, unsafe paths, incomplete committed dependency inputs, or dependency size limits exceeded.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 1;
        }

        await output.WriteLineAsync("Dependency snapshot generated from committed lockfiles without package restore.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Previews, or with <see cref="DependencySubmitOptions.Force"/> submits, a dependency snapshot.</summary>
    private static async Task<int> SubmitDependencySnapshot(DependencySubmitOptions options, HttpClient? httpClient, TextWriter output, CancellationToken ct)
    {
        using var connection = GitHubConnections.FromEnvironment(httpClient, RepoConfigCommandLine.UserAgent, "dependency submission");
        await GitHubDependencySubmission.Run(options, connection, output, ct).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Verifies the license exceptions in the consumer configuration. On success, appends
    /// <c>packages=pkg:nuget/&lt;id&gt;@&lt;version&gt;,...</c> to <paramref name="githubOutput"/> when it is given.
    /// </summary>
    /// <exception cref="InvalidOperationException">The consumer configuration has no licenseExceptions section.</exception>
    private static async Task<int> VerifyLicenseExceptions(string rootPath, string? githubOutput, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var (issues, packageUrls) = await LicenseExceptionVerifier.Verify(rootPath, ct).ConfigureAwait(false);
        if (issues.Count > 0)
        {
            return await VerificationReport.Write(issues, string.Empty, "License exception verification failed:", output, error, ct).ConfigureAwait(false);
        }

        var packages = string.Join(',', packageUrls);
        if (githubOutput is not null)
        {
            await new KeyValueOutputFile(Path.GetFullPath(githubOutput, rootPath)).Write([new("packages", packages)], ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync($"License exceptions are current: {packages}".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
