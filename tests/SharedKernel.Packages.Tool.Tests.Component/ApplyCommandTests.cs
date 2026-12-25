using static SharedKernel.Packages.Tool.Tests.Component.ApplyHarness;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests the <c>apply</c> command with scripted package tools; nothing is installed.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ApplyCommandTests
{
    private const string Configuration = """{"version":1,"packages":{"apt":["example-tool"],"cargo":["example-crate=1.2.3"]}}""";

    [Fact]
    public async Task By_default_the_changes_and_their_privilege_are_listed_and_nothing_is_installed()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var observer = NothingInstalled();
        var installer = ScriptedProcessRunner.InOrder();

        // Act
        var (exitCode, output, error) = await Run(repository.Path, observer, installer);

        // Assert
        exitCode.ShouldBe(1);
        error.ShouldBe(string.Empty);
        output.ShouldBe("apt: install example-tool (elevated)\ncargo: install example-crate=1.2.3 (unprivileged)\nPreview only. Pass --execute to install.\n");
        installer.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_without_elevation_installs_only_the_unprivileged_changes()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var installer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var (exitCode, output, _) = await Run(repository.Path, NothingInstalled(), installer, "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldContain("apt: install example-tool: elevation denied", StringComparison.Ordinal);
        output.ShouldContain("cargo: install example-crate=1.2.3: applied", StringComparison.Ordinal);
        installer.Runs.ShouldHaveSingleItem().StartInfo.FileName.ShouldBe("/fake/cargo-binstall");
    }

    [Fact]
    public async Task Execute_reads_the_installed_state_again_and_succeeds_only_when_it_matches()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{"snap":["example"]}}""");
        var installed = false;
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(0, Snaps(installed)));
        var installer = ScriptedProcessRunner.Answering(_ =>
        {
            installed = true;
            return new ProcessOutput(0, "");
        });

        // Act
        var (exitCode, output, error) = await Run(repository.Path, observer, installer, "--execute", "--allow-elevation");

        // Assert
        exitCode.ShouldBe(0);
        error.ShouldBe(string.Empty);
        output.ShouldBe("snap: install example: applied\nAll 1 declared packages are installed.\n");
    }

    [Fact]
    public async Task A_change_that_reports_success_but_is_still_missing_fails_the_run()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{"cargo":["example-crate=1.2.3"]}}""");
        var installer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var (exitCode, output, _) = await Run(repository.Path, NothingInstalled(), installer, "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldContain("cargo: still needed: install example-crate=1.2.3", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_tool_fails_the_run_and_installs_nothing_for_that_manager()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var installer = ScriptedProcessRunner.InOrder();

        // Act
        var (exitCode, output, error) = await Run(repository.Path, NothingInstalled(), installer, static command => command == "cargo" ? null : "/fake/" + command, "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldBe("apt: install example-tool: elevation denied; pass --allow-elevation\napt: still needed: install example-tool\n");
        error.ShouldContain("cargo was not found on PATH", StringComparison.Ordinal);
        installer.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Npm_declared_through_mise_is_read_through_mise_by_plan()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{"npm":["example"]},"installation":{"npm":"mise"}}""");
        var observer = ScriptedProcessRunner.Answering(static run => run.StartInfo.ArgumentList[0] == "which"
            ? new ProcessOutput(0, $"/selected/{run.StartInfo.ArgumentList[1]}\n")
            : new ProcessOutput(0, """{"dependencies":{"example":{"version":"1.0.0"}}}"""));

        // Act
        var (exitCode, output, _) = await PackagesToolHarness.Run(repository.Path, observer, PackagesToolHarness.ResolveAll);

        // Assert
        exitCode.ShouldBe(0);
        output.ShouldBe("All 1 declared packages are installed.\n");
        observer.Runs[^1].StartInfo.FileName.ShouldBe("/fake/mise");
    }
}
