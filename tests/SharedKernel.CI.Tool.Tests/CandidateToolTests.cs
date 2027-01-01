using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests <c>install-candidate-tools</c>, which installs the tools of a manifest from a pinned candidate.</summary>
[TestScope(TestScope.Component)]
public sealed class CandidateToolTests
{
    private const string Tool = CandidateToolScenario.Tool;
    private const string Version = CandidateStagingScope.Version;

    [Theory]
    [InlineData(null, "would install " + Version)]
    [InlineData("1.0.0", "would update 1.0.0 to " + Version)]
    [InlineData("9.0.0", "would update 9.0.0 to " + Version)]
    public async Task A_preview_names_the_pending_tool_and_changes_nothing(string? installed, string change)
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        if (installed is not null)
        {
            consumer.Install(installed);
        }

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.ShouldBe($"{Tool}: {change}\n", "The tool of another vendor is left out.");
        consumer.Changes.ShouldBeEmpty();
        consumer.Scope.ShouldHaveNoOutput();
    }

    [Theory]
    [InlineData(null, "installed " + Version)]
    [InlineData("1.0.0", "updated 1.0.0 to " + Version)]
    public async Task Force_installs_the_verified_package_and_a_second_run_changes_nothing(string? installed, string change)
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        if (installed is not null)
        {
            consumer.Install(installed);
        }

        // Act
        var first = await consumer.Run(TestContext.Current.CancellationToken, "--force");
        var second = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        first.ShouldSucceed();
        first.Output.ShouldContain($"{Tool}: {change}\n", StringComparison.Ordinal);
        second.ShouldSucceed();
        second.Output.ShouldBe($"{Tool}: {Version} is current\n");
        consumer.Changes.ShouldBe([$"update {Tool} --tool-path <tools> --version {Version} --allow-downgrade --configfile"]);
        consumer.Scope.ShouldHaveRemovedScratch();
    }

    [Fact]
    public async Task A_package_that_does_not_match_the_pin_is_never_installed()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        await File.WriteAllTextAsync(Path.Combine(consumer.Scope.Feed, $"PandaBear.SharedKernel.CI.Tool.{Version}.nupkg"), "changed", TestContext.Current.CancellationToken);

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("does not match its pinned SHA-256 hash", StringComparison.Ordinal);
        consumer.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_manifest_version_that_differs_from_the_pin_is_refused_with_both_versions()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        consumer.WriteManifest("1.0.0");

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain($"has {Tool} 1.0.0, but the pin has {Version}.", StringComparison.Ordinal);
        consumer.Changes.ShouldBeEmpty();
        consumer.Scope.ShouldHaveNoOutput();
    }

    [Theory]
    [InlineData("PandaBear.SharedKernel.CI.Tool", 1, "")]
    [InlineData("PandaBear.SharedKernel.Unknown.Tool", 2, "does not declare the tool PandaBear.SharedKernel.Unknown.Tool")]
    [InlineData("aspire.cli", 2, "has aspire.cli 17.0.1, but the pin has")]
    public async Task A_selected_tool_must_be_in_the_manifest_and_have_the_pinned_version(string selected, int exitCode, string error)
    {
        // Arrange
        using var consumer = new CandidateToolScenario();

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--tool", selected);

        // Assert
        result.ExitCode.ShouldBe(exitCode);
        result.Error.ShouldContain(error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{ \"tools\": { \"PandaBear.SharedKernel.Other.Tool\": { \"version\": \"" + Version + "\" } } }", "has no package of the tool PandaBear.SharedKernel.Other.Tool")]
    [InlineData("{ \"tools\": { \"aspire.cli\": { \"version\": \"17.0.1\" } } }", "declares no tool whose package ID starts with")]
    [InlineData("{ \"tools\": { \"aspire.cli\": { \"version\": null } } }", "is not a valid tool manifest")]
    [InlineData("{ }", "is not a valid tool manifest")]
    [InlineData("[", "is not a valid tool manifest")]
    public async Task A_manifest_without_a_usable_tool_is_refused(string manifest, string error)
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        consumer.WriteManifestText(manifest);

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_update_that_installs_nothing_fails()
    {
        // Arrange
        using var consumer = new CandidateToolScenario { UpdateDoesNothing = true };

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain($"dotnet reported success, but {Tool} {Version} is not complete in", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_that_is_not_JSON_is_refused()
    {
        // Arrange
        using var consumer = new CandidateToolScenario { ListAnswer = "Package Id  Version" };
        consumer.Install("1.0.0");

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("The answer of dotnet tool list is not valid", StringComparison.Ordinal);
        consumer.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_package_that_changes_after_the_staging_is_never_installed()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        await using var output = new PackageReplacingWriter(Path.Combine(consumer.Scope.Output, $"PandaBear.SharedKernel.CI.Tool.{Version}.nupkg"));

        // Act
        var failure = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(async () => await consumer.Install(output, TestContext.Current.CancellationToken));

        // Assert
        failure.Message.ShouldContain("does not match its pinned SHA-256 hash", StringComparison.Ordinal);
        consumer.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pinned_version_without_its_command_or_from_another_build_is_repaired(bool commandIsMissing)
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        if (commandIsMissing)
        {
            consumer.InstallPinned();
            consumer.DeleteCommand();
        }
        else
        {
            consumer.Install(Version);
        }

        // Act
        var preview = await consumer.Run(TestContext.Current.CancellationToken);
        var repair = await consumer.Run(TestContext.Current.CancellationToken, "--force");
        var again = await consumer.Run(TestContext.Current.CancellationToken);

        // Assert
        preview.ExitCode.ShouldBe(1, preview.Error);
        preview.Output.ShouldBe($"{Tool}: would repair {Version}, which is incomplete or another build\n");
        repair.ShouldSucceed();
        repair.Output.ShouldContain($"{Tool}: repaired {Version}", StringComparison.Ordinal);
        consumer.Changes[0].ShouldBe("uninstall " + Tool);
        again.ShouldSucceed();
    }

    [Fact]
    public async Task A_tool_that_fails_does_not_stop_the_next_one()
    {
        // Arrange
        using var consumer = new CandidateToolScenario { FailingTool = Tool };
        consumer.DeclareTwoTools();

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldStartWith($"{Tool}: Command failed (1)", StringComparison.Ordinal);
        result.Output.ShouldContain($"{CandidateToolScenario.SecondTool}: installed {Version}\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_preview_of_a_release_sends_no_request_and_force_downloads_the_packages()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();

        // Act
        var preview = await consumer.RunFromRelease(TestContext.Current.CancellationToken);
        var requestsOfPreview = consumer.Requests;
        var install = await consumer.RunFromRelease(TestContext.Current.CancellationToken, "--force");

        // Assert
        preview.ExitCode.ShouldBe(1, preview.Error);
        requestsOfPreview.ShouldBeEmpty();
        install.ShouldSucceed();
        consumer.Requests.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Dotnet_sends_no_usage_data_and_gets_no_forge_token()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        consumer.Environments.ShouldNotBeEmpty();
        consumer.Environments.ShouldAllSatisfy(static environment =>
        {
            environment["DOTNET_CLI_TELEMETRY_OPTOUT"].ShouldBe("1");
            environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"].ShouldBe("false");
            environment["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"].ShouldBe("false");
            ProcessEnvironment.ForgeTokenVariableNames.Any(environment.ContainsKey).ShouldBeFalse("No forge token reaches dotnet.");
        });
    }

    [Fact]
    public async Task A_manifest_version_cannot_start_a_line_of_its_own()
    {
        // Arrange
        using var consumer = new CandidateToolScenario();
        consumer.WriteManifest("1.0.0\\nforged");

        // Act
        var result = await consumer.Run(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldNotContain("\nforged", StringComparison.Ordinal);
    }
}
