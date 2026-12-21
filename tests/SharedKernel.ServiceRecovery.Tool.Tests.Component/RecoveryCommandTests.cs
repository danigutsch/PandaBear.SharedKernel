using SharedKernel.InfrastructureInventory;

namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks explicit project, custody and independent source requirements before any native operation.</summary>
public sealed class RecoveryCommandTests
{
    [Fact]
    public void Restore_requires_both_site_deployments_and_an_independent_identity()
    {
        // Act
        var parsed = RecoveryCommand.Create().Parse(["restore", "--site", "target.yaml", "--service", "git", "--project", "target"]);

        // Assert
        parsed.Errors.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Invalid_site_input_is_rejected_without_disclosing_a_value_or_starting_the_runtime()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var input = Path.Join(root.Path, "malformed.yaml");
        var ct = TestContext.Current.CancellationToken;
        const string privateValue = "private-site-field-sentinel";
        await File.WriteAllTextAsync(input, "schemaVersion: " + privateValue, ct);
        var parsed = RecoveryCommand.Create().Parse(["backup", "--site", input, "--host", "host-a", "--service", "forge", "--project", "test",
            "--compose", Path.Join(root.Path, "compose.yaml"), "--archive", Path.Join(root.Path, "capture.age")]);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exit = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error }, ct);

        // Assert
        exit.ShouldBe(2);
        error.ToString().ShouldNotContain(privateValue, StringComparison.Ordinal);
        output.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("backup --site missing.yaml --host host-a --service forge --project test --compose compose.yaml --archive capture.age", 0)]
    [InlineData("backup --site missing.yaml --host host-a --service forge --project test --compose compose.yaml --archve capture.age", 1)]
    public async Task Diagram_directive_reports_whether_a_command_line_parses_without_running(string commandLine, int expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(commandLine);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = RecoveryCommand.Create().Parse(["[diagram]", .. commandLine.Split(' ')]);

        // Act
        var exit = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(expected, "Consumer caller tests read the parse result from the exit code.");
        output.ToString().ShouldContain("[ backup", StringComparison.Ordinal);
        output.ToString().ShouldNotContain("Service recovery operation completed.", StringComparison.Ordinal);
        error.ToString().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("backup")]
    [InlineData("fence")]
    [InlineData("verify")]
    [InlineData("restore")]
    public void Provides_documented_native_recovery_modes(string mode)
    {
        // Act
        var command = RecoveryCommand.Create().Subcommands.ShouldHaveSingleItem(command => command.Name == mode);

        // Assert
        command.Options.Select(option => option.Name).ShouldContain("--project");
        command.Options.Select(option => option.Name).ShouldContain("--archive");
    }

    [Theory]
    [InlineData("backup")]
    [InlineData("restore")]
    public void Takes_the_token_through_the_same_credentials_options_as_the_inventory(string mode)
    {
        // Act
        var parsed = RecoveryCommand.Create().Parse([mode, "--credentials", "credentials.yaml", "--credentials-identity", "/custody/site.agekey"]);

        // Assert
        parsed.Errors.ShouldNotContain(error => error.Message.Contains("--credentials", StringComparison.Ordinal));
        RecoveryCommand.Create().Parse([mode, "--token-env", "OTHER"]).UnmatchedTokens.ShouldContain("--token-env");
    }

    [Fact]
    public async Task An_unreadable_credentials_document_is_refused_before_the_site_is_read()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var ct = TestContext.Current.CancellationToken;
        var credentials = Path.Join(root.Path, "credentials.yaml");
        await File.WriteAllTextAsync(credentials, "version: 2\n", ct);
        var parsed = RecoveryCommand.Create().Parse(["backup", "--site", Path.Join(root.Path, "missing.yaml"), "--host", "host-a", "--service", "forge",
            "--project", "test", "--compose", Path.Join(root.Path, "compose.yaml"), "--archive", Path.Join(root.Path, "capture.age"), "--credentials", credentials]);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exit = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Output = output, Error = error }, ct);

        // Assert
        exit.ShouldBe(2);
        error.ToString().ShouldBe("The credentials document cannot be read or is invalid." + Environment.NewLine);
        output.ToString().ShouldBeEmpty();
    }

    [Fact]
    public void Refuses_a_project_that_differs_from_the_host_management_declaration()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path);

        // Act
        Action select = () => scenario.Instance("different-project");

        // Assert
        select.ShouldThrow<ArgumentException>();
        scenario.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void Rejects_an_undeclared_service_before_contacting_the_runtime()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var compose = Path.Join(root.Path, "compose.yaml");
        File.WriteAllText(compose, "services: {}\n");
        var site = new Inventory([], [], []);

        // Act
        Action select = () => RecoveryDeployment.Select(site, "not-placed", "git", "project", compose);

        // Assert
        select.ShouldThrow<ArgumentException>();
    }
}
