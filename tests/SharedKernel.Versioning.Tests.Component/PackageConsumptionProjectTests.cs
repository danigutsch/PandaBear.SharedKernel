namespace SharedKernel.Versioning.Tests.Component;

/// <summary>
/// Tests the consumer projects that package consumption generates from the samples to restore, build, and run the packages.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class PackageConsumptionProjectTests
{
    [Fact]
    public static async Task Consumer_projects_audit_every_dependency_at_every_severity_as_errors()
    {
        // Arrange
        const string ResultPrefix = "Package consumption checks passed. Evidence workspace: ";
        using var temporary = new TemporaryReleasePrepDirectory();
        var manifest = temporary.WriteCandidate();
        await temporary.WriteConsumptionSamples("Consumed sample", TestContext.Current.CancellationToken);

        // Act
        var result = await VersioningCommandLineRunner.Run("consume-candidate", "--candidate", manifest, "--repo-root", temporary.Root);
        using var evidence = new EvidenceWorkspaces(result);

        // Assert
        result.ShouldSucceed();
        var workspace = result.Output[ResultPrefix.Length..].Trim();
        foreach (var sample in new[] { "BasicResults.Sample", "Mediator.Sample", "HttpRequests.Sample" })
        {
            // WHY: without --framework, the samples are consumed as the repository framework in that framework's folder of the workspace.
            var project = await File.ReadAllTextAsync(Path.Combine(workspace, TestTargetFramework.Moniker, sample, sample + ".csproj"), TestContext.Current.CancellationToken);
            project.ShouldContain("<TreatWarningsAsErrors>true</TreatWarningsAsErrors>", StringComparison.Ordinal, sample);
            project.ShouldContain("<NuGetAudit>true</NuGetAudit>", StringComparison.Ordinal, sample);
            project.ShouldContain("<NuGetAuditMode>all</NuGetAuditMode>", StringComparison.Ordinal, sample);
            project.ShouldNotContain("NuGetAuditLevel", StringComparison.Ordinal, $"{sample} keeps NuGet's default level, low, so advisories of every severity fail the consumer.");
        }
    }

    [Fact]
    public static async Task Only_a_sample_that_declares_native_support_is_published_natively()
    {
        // Arrange
        using var temporary = new TemporaryReleasePrepDirectory();
        temporary.WriteCandidate();
        await temporary.WriteConsumptionSamples("Consumed sample", TestContext.Current.CancellationToken);
        var native = Path.Combine(temporary.Root, "samples", "Mediator", "Mediator.Sample", "Mediator.Sample.csproj");
        var project = await File.ReadAllTextAsync(native, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(native, project.Replace("<OutputType>", "<IsAotCompatible>true</IsAotCompatible><OutputType>", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        var runner = new RecordingProcessRunner();
        var options = new PackageConsumptionOptions(temporary.Root, temporary.PackageDirectory, "1.0.0", NativeAot: true) { Frameworks = [TestTargetFramework.Moniker] };
        await using var output = new InvariantStringWriter();

        // Act
        await PackageConsumption.Run(runner.Commands, options, output, TextWriter.Null, TestContext.Current.CancellationToken);

        // Assert
        using var evidence = new EvidenceWorkspaces(new CommandRun(0, output.ToString(), string.Empty));
        var published = runner.Processes.Where(static process => process.Arguments is ["publish", ..]).ToArray();
        published.ShouldHaveSingleItem().Arguments[1].ShouldEndWith("Mediator.Sample.csproj", StringComparison.Ordinal);
    }
}
