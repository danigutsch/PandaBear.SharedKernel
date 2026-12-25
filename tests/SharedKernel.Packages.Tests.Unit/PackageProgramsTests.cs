using System.Runtime.Versioning;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests that search paths select unprivileged programs and never a program that runs elevated.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackageProgramsTests
{
    private const string Declaration = """{"cargo":["example=1.2.3"],"snap":["example-app"],"apt":["example-tool"]}""";
    private const string SearchPaths = """ "installation":{"searchPaths":[".cargo/bin",".local/bin"]}""";

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Programs_in_a_search_path_win_and_their_children_search_it_first()
    {
        // Arrange
        using var scenario = new PackageSetupScenario("""{"cargo":["example=1.2.3"]}""", SearchPaths);
        var directory = Path.Combine(scenario.Home, ".cargo", "bin");
        FakeExecutable.WriteScript(Path.Combine(directory, "cargo"), "exit 1\n");
        FakeExecutable.WriteScript(Path.Combine(directory, "cargo-binstall"), "exit 1\n");

        // Act
        await scenario.Apply();

        // Assert
        var programs = scenario.Host.Runs.Where(static run => run.FileName != "/usr/bin/sudo").ToArray();
        programs.Select(static run => run.FileName).Distinct().ShouldBe([Path.Combine(directory, "cargo"), Path.Combine(directory, "cargo-binstall")]);
        programs.ShouldAllSatisfy(run => run.Environment["PATH"].ShouldNotBeNull()
            .ShouldStartWith($"{directory}{Path.PathSeparator}{Path.Combine(scenario.Home, ".local/bin")}{Path.PathSeparator}", StringComparison.Ordinal));
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Search_paths_never_reach_an_elevated_program()
    {
        // Arrange
        using var scenario = new PackageSetupScenario(
            Declaration, SearchPaths + ",\"prerequisites\":{\"apt\":[\"snapd\"]},\"snapConnections\":[{\"snap\":\"example-app\",\"plug\":\"network\"}]");
        foreach (var program in new[] { "sudo", "snap", "apt-get", "apt-cache", "stat" })
        {
            FakeExecutable.WriteScript(Path.Combine(scenario.Home, ".cargo", "bin", program), "exit 1\n");
        }

        // Act
        await scenario.Apply();

        // Assert
        var elevated = scenario.Host.Runs.Where(static run => run.FileName.EndsWith("sudo", StringComparison.Ordinal)).ToArray();
        elevated.Length.ShouldBe(4, string.Join('\n', scenario.Host.Commands));
        elevated.ShouldAllSatisfy(run =>
        {
            run.FileName.ShouldBe("/usr/bin/sudo");
            run.ArgumentList[1].ShouldStartWith("/usr/bin/", StringComparison.Ordinal);
            run.ArgumentList.ShouldNotContain(argument => argument.Contains(scenario.Home, StringComparison.Ordinal));
            run.Environment["PATH"].ShouldBe(Environment.GetEnvironmentVariable("PATH"));
        });
    }

    [Fact]
    public async Task Without_search_paths_the_runner_is_unchanged()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("""{"version":1,"packages":{"npm":["example"]}}""");
        var configuration = await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);
        var runner = ScriptedProcessRunner.InOrder();

        // Act
        var programs = await PackagePrograms.Select(
            configuration,
            new PackageSetupHost(
                InstallerSamples.Executables(), runner, runner, static () => throw new InvalidOperationException("Nothing is downloaded."), repository.Path, repository.Path),
            TestContext.Current.CancellationToken);

        // Assert
        programs.Wrap(runner).ShouldBeSameAs(runner);
        programs.Find("npm").ShouldBe("/fake/npm");
        runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public void A_policy_refuses_a_search_path_outside_the_home_directory()
    {
        // Arrange
        Action create = static () => _ = new PackageInstallationPolicy(searchPaths: ["/usr/local/bin"]);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("searchPaths");
    }
}
