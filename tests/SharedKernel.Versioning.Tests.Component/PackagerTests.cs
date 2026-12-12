using SharedKernel.Processes;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>Tests the dev pack and the package consumption check through the packager that the tool calls.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class PackagerTests
{
    private const string Version = "0.1.0-dev.local";
    private static readonly ExecutableMap UsrBin = new(static command => "/usr/bin/" + command);

    [Fact]
    public static async Task A_dev_pack_packs_the_named_project_and_returns_the_absolute_feed()
    {
        // Arrange
        using var repository = new DevPackRepository();
        var project = repository.AddProject("SharedKernel.Results", "PandaBear.SharedKernel.Results");
        var cache = Path.Combine(repository.Root, "nuget-packages");
        var runner = ScriptedProcessRunner.Answering(static _ => new ProcessOutput(0, string.Empty));
        var packager = new Packager(runner, UsrBin);
        var options = new DevPackOptions(repository.Feed, Version, repository.Root, ["SharedKernel.Results"], repository.Root, NuGetPackages: cache);
        using var output = new InvariantStringWriter();

        // Act
        var feed = await packager.PackDev(options, output, TestContext.Current.CancellationToken);

        // Assert
        feed.ShouldBe(repository.Feed);
        var pack = runner.Runs.ShouldHaveSingleItem();
        pack.Arguments[0].ShouldBe("pack");
        pack.Arguments[1].ShouldBe(project);
        output.ToString().ShouldContain("Packed PandaBear.SharedKernel.Results " + Version + " (no cached copy in " + cache + ")", StringComparison.Ordinal);
        output.ToString().ShouldContain("SharedKernel dev packages: " + repository.Feed, StringComparison.Ordinal);
    }

    [Fact]
    public static async Task A_package_consumption_check_refuses_a_feed_without_packages()
    {
        // Arrange
        using var repository = new DevPackRepository();
        Directory.CreateDirectory(repository.Feed);
        var runner = ScriptedProcessRunner.Answering(static _ => new ProcessOutput(0, string.Empty));
        var packager = new Packager(runner, UsrBin);
        var options = new PackageConsumptionOptions(repository.Root, repository.Feed, Version);
        Func<Task> check = async () => await packager.ConsumePackages(options, TextWriter.Null, TextWriter.Null, TestContext.Current.CancellationToken);

        // Act
        var failure = await check.ShouldThrow<ArgumentException>();

        // Assert
        failure.Message.ShouldBe("Candidate feed contains no packages.");
        runner.Runs.ShouldBeEmpty();
    }
}
