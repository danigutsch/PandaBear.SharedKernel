using System.Diagnostics;
using static SharedKernel.RepoConfig.Tool.Tests.Component.SdkBootstrapTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Lints the generated shell bootstrap as strictly as a consuming repository may.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class SdkBootstrapLintTests
{
    [ShellCheckFact]
    public async Task The_generated_shell_script_passes_every_optional_shellcheck_rule()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var workspace = new TemporaryRepoConfigWorkspace();
        var creation = await Scaffold(workspace);
        var startInfo = new ProcessStartInfo("shellcheck", ["--norc", "--enable=all", "--severity=style", "scripts/bootstrap-dotnet.sh"])
        {
            WorkingDirectory = workspace.RootPath,
            RedirectStandardOutput = true,
        };

        // Act
        using var process = Process.Start(startInfo);
        process.ShouldNotBeNull();
        var findings = await process.StandardOutput.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        process.ExitCode.ShouldBe(0, findings);
    }
}
