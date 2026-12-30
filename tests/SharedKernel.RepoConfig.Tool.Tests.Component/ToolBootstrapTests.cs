namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Runs the generated tool bootstrap against a fake download and a fake <c>dotnet</c>.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class ToolBootstrapTests
{
    private const string WrongHash = "0000000000000000000000000000000000000000000000000000000000000000";

    [UnixTheory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task The_verified_ci_tool_previews_or_installs_and_its_exit_code_is_returned(bool install, int exitCode)
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        string[] options = install ? ["--install"] : [];
        string[] force = install ? ["--force"] : [];

        // Act
        var result = await scope.Run(options, TestContext.Current.CancellationToken, exitCode);

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.StandardError);
        var arguments = scope.DotnetArguments();
        arguments[0].ShouldEndWith("/tool/tools/net11.0/any/SharedKernel.CI.Tool.dll", StringComparison.Ordinal);
        arguments[1..].ShouldBe([
            "install-candidate-tools", "--root", scope.Root, "--output", scope.Root + "/bin/sharedkernel-feed",
            "--tool-path", scope.PathFor("home/.dotnet/tools"), "--repository", "owner/library", "--forge", "github", .. force,
        ]);
        scope.Download().ShouldContain($"https://github.com/owner/library/releases/download/v1.2.3-alpha.4.1/{ToolBootstrapScope.Package}", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(scope.PathFor("tmp")).ShouldBeEmpty("The temporary directory is removed.");
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_package_with_another_hash_never_runs(bool fromFeed)
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.WritePin(WrongHash);
        if (fromFeed)
        {
            scope.FillFeed();
        }

        // Act
        var result = await scope.Run(["--install"], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("does not match its pinned SHA-256 hash", StringComparison.Ordinal);
        scope.FileExists("log.dotnet").ShouldBeFalse();
        scope.FileExists("log.curl").ShouldBe(!fromFeed);
    }

    [UnixFact]
    public async Task A_package_in_the_feed_needs_no_download()
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.FillFeed();

        // Act
        var result = await scope.Run([], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.FileExists("log.curl").ShouldBeFalse();
    }

    [UnixFact]
    public async Task The_sdk_in_the_home_directory_is_used_when_none_is_on_the_path()
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.MoveDotnetHome();

        // Act
        var result = await scope.Run([], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.DotnetArguments()[1].ShouldBe("install-candidate-tools");
    }

    [UnixFact]
    public async Task A_missing_sdk_is_named_before_a_download()
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.DeleteDotnet();

        // Act
        var result = await scope.Run([], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("bootstrap-dotnet.sh --install", StringComparison.Ordinal);
        scope.FileExists("log.curl").ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("1.0/../../x", "owner/library", "packageVersion")]
    [InlineData("1.2.3-alpha.4.1", "owner/library/../../x", "libraryRepository")]
    [InlineData("1.2.3-alpha.4.1", "owner/..", "libraryRepository")]
    [InlineData("9.9.9", "owner/library", "SHA-256 hash of")]
    public async Task A_pin_that_cannot_name_the_package_is_refused(string version, string repository, string problem)
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.WritePin(WrongHash, version, repository);

        // Act
        var result = await scope.Run([], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(problem, StringComparison.Ordinal);
        scope.FileExists("log.curl").ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 134, 0)]
    [InlineData(false, 0, 1)]
    [InlineData(false, 0, 150)]
    public async Task A_failure_is_never_reported_as_a_tool_that_differs(bool install, int toolExitCode, int probeExitCode)
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        string[] options = install ? ["--install"] : [];

        // Act
        var result = await scope.Run(options, TestContext.Current.CancellationToken, toolExitCode, probeExitCode);

        // Assert
        result.ExitCode.ShouldBe(2);
    }

    [UnixFact]
    public async Task The_sdk_in_the_home_directory_replaces_one_on_the_path_that_cannot_run_the_tool()
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        scope.AddWorkingDotnetAtHome();

        // Act
        var result = await scope.Run([], TestContext.Current.CancellationToken, probeExitCode: 150);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        scope.DotnetArguments()[1].ShouldBe("install-candidate-tools");
    }

    [UnixTheory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public async Task Without_a_home_directory_the_tool_path_must_be_named(bool named, int exitCode)
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();
        string[] options = named ? ["--tool-path", "tools"] : [];

        // Act
        var result = await scope.Run(options, TestContext.Current.CancellationToken, withHome: false);

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.StandardError);
    }

    [ShellCheckFact]
    public async Task The_script_passes_every_optional_shellcheck_rule()
    {
        // Arrange
        using var scope = await ToolBootstrapScope.Create();

        // Act
        var result = await TestProcess.Run(
            "shellcheck", scope.PathFor(""), ["--norc", "--enable=all", "--severity=style", ToolBootstrapScope.Script], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardOutput);
    }
}
