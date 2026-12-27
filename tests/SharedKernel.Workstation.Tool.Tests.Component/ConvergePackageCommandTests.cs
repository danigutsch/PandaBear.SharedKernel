using System.Runtime.Versioning;
using SharedKernel.Packages;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>converge</c> installs the release assets and packages that the repository declares.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergePackageCommandTests
{
    private const string Forget = "/usr/bin/sudo -k";
    private const string Cached = "The credentials of sudo can still be cached. Run sudo -k.";
    private const string Hash = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string Packages = """{ "version": 1, "packages": {} }""";

    private static readonly ProcessOutput Broken = new(1, string.Empty, "sudo: broken");

    [LinuxFact]
    public async Task Declared_assets_and_packages_run_between_the_files_and_the_session()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        await host.WriteExternal();
        host.Harness.Write(PackagesConfiguration.RelativePath, Packages);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldSucceedQuietly();
        Outcomes(run).ShouldBe(["home-files: applied", "externals: applied", "packages: matches", "externals-decoded: matches", "dconf: applied"]);
        Path.Join(host.Harness.Root, "share/tool/tool.txt").ShouldExistAsFile();
    }

    [LinuxFact]
    public async Task A_failed_asset_blocks_the_packages_and_keeps_the_files()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        await host.WriteExternal(Hash);
        host.Harness.Write(PackagesConfiguration.RelativePath, Packages);

        // Act
        var run = await host.Apply();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        Outcomes(run).ShouldBe(["home-files: applied", "externals: failed", "packages: blocked", "externals-decoded: blocked", "dconf: blocked"]);
        host.HomeFile.ShouldExistAsFile();
    }

    [LinuxFact]
    public async Task Root_and_account_packages_are_installed_and_leave_no_credentials()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        host.WritePackages();

        // Act
        var run = await host.Apply("--allow-elevation");

        // Assert
        run.ShouldSucceedQuietly();
        Outcomes(run).ShouldBe(["home-files: applied", "packages: applied", "dconf: applied"]);
        host.Harness.Commands[^1].ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task Credentials_that_the_packages_leave_start_no_later_program_and_exit_2()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        host.WritePackages();
        host.Forgotten = Broken;

        // Act
        var run = await host.Apply("--allow-elevation");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, Cached);
        host.Harness.Commands.SkipWhile(static command => command != Forget).ShouldAllSatisfy(
            static command => command.ShouldNotContain("/example/", StringComparison.Ordinal), "A program of the account could elevate with the credentials.");
        Outcomes(run)[^1].ShouldBe("dconf: blocked");
    }

    [LinuxFact]
    public async Task Credentials_that_stay_after_a_cancellation_of_the_packages_are_reported()
    {
        // Arrange
        using CancellationTokenSource cancellation = new();
        using ConvergeScenario host = new(HomeFiles);
        host.WritePackages();
        host.Forgotten = Broken;
        host.Changing = _ =>
        {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        };

        // Act
        var run = await host.Harness.Run(cancellation.Token, ["converge", "apply", "--allow-elevation"]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, Cached);
    }

    [LinuxFact]
    public async Task Without_elevation_the_packages_of_root_are_refused_and_hold_back_what_needs_them()
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Dconf);
        await host.WriteExternal();
        host.WritePackages();

        // Act
        var run = await host.Apply();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        Outcomes(run)[1..].ShouldBe(["externals: applied", "packages: refused", "externals-decoded: blocked", "dconf: blocked"]);
        host.Harness.Started.ShouldNotContain(static command => command.Contains("sudo", StringComparison.Ordinal));
        host.Harness.Started.ShouldContain(static command => command.StartsWith("/example/cargo-binstall", StringComparison.Ordinal));
    }

    [LinuxTheory]
    [InlineData(ExternalsConfiguration.RelativePath, """{ "version": 1 }""")]
    [InlineData(PackagesConfiguration.RelativePath, Packages)]
    public async Task An_untrusted_declaration_stops_before_any_observation(string path, string content)
    {
        // Arrange
        using ConvergeScenario host = new(HomeFiles, Ufw);
        host.Harness.Write(path, content);
        File.SetUnixFileMode(Path.Join(host.Harness.Root, path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);

        // Act
        var run = await host.Apply();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, path);
        host.Harness.Commands.ShouldBeEmpty();
        host.HomeFile.ShouldNotExistAsFile();
    }
}
