using System.Runtime.Versioning;
using SharedKernel.Packages;
using static SharedKernel.Workstation.Tool.Tests.Component.ConvergeScenario;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests how <c>converge</c> installs the release assets and packages that the repository declares.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class ConvergePackageCommandTests
{
    private const string Hash = "0000000000000000000000000000000000000000000000000000000000000000";
    private const string Packages = """{ "version": 1, "packages": {} }""";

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
