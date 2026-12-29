using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the options of the checks of the fleet, and what is written with <c>--verbose</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "FleetCommands")]
public sealed class FleetCommandTests
{
    private const string Vault = "/usr/bin/vault";

    [LinuxTheory]
    [InlineData("--verbose")]
    [InlineData("-v")]
    public async Task Verbose_adds_the_details_of_each_machine(string option)
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteFleet();

        // Act
        var run = await harness.Run("status", "--fleet", option);

        // Assert
        run.ShouldSucceed();
        var lines = run.Output.Split('\n');
        lines.Where(static line => line.StartsWith("detail ", StringComparison.Ordinal)).ShouldBe(
        [
            "detail   desktop  credentials: vault",
            $"detail   desktop  path: {harness.Root}",
            "detail   desktop  path: /srv",
            "detail   laptop  credentials: credential file",
            $"detail   laptop  path: {harness.Root}",
            "detail   laptop  path: /srv",
            "detail   spare  reason: stored in a cupboard",
            "detail   spare  blocked by: a missing disk",
        ]);
        run.Output.ShouldNotContain("item-name", StringComparison.Ordinal);
        run.Output.ShouldNotContain("secret-text", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Verbose_adds_the_details_of_a_source()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var status = await harness.Run("status", "-v");
        var proof = await harness.Run("restore-proof", "home", "-v");

        // Assert
        var expected = $"detail   home  credentials: credential file\ndetail   home  path: {harness.Root}\ndetail   home  path: /srv\n";
        status.Output.ShouldEndWith(expected, StringComparison.Ordinal);
        proof.Output.ShouldContain(expected + "passed   kept.txt", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task The_inventory_of_the_readme_is_valid()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteFleet(ToolReadme.Read().Split("### Fleet inventory\n")[1].Split("```json\n")[1].Split("```")[0]);

        // Act
        var run = await harness.Run("status", "--fleet");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("passed   phone", StringComparison.Ordinal);
        run.Output.ShouldContain("dormant  spare", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Without_verbose_no_detail_is_written()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteFleet();

        // Act
        var run = await harness.Run("status", "--fleet");

        // Assert
        run.ShouldSucceed();
        run.Output.TrimEnd('\n').Split('\n').Length.ShouldBe(3);
        run.Output.ShouldEndWith("dormant  spare  The machine is declared dormant.\n", StringComparison.Ordinal);
        run.Output.ShouldNotContain("cupboard", StringComparison.Ordinal);
        run.Output.ShouldNotContain("/srv", StringComparison.Ordinal);
        run.Output.ShouldNotContain("credential", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_path_of_the_server_cannot_reorder_or_break_the_line()
    {
        // Arrange
        using BackupsHarness harness = new() { OtherPath = "/a\u202Eb\u2028c" };

        // Act
        var run = await harness.Run("status", "--verbose");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain(@"path: /a\u202Eb\u2028c", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(@"/a\u001b[2Jb")]
    [InlineData(@"/a\npassed   other  forged")]
    [InlineData(@"/a\u009bb")]
    public async Task A_control_character_in_a_path_of_the_server_is_never_written(string path)
    {
        // Arrange
        using BackupsHarness harness = new() { OtherPath = path };

        // Act
        var run = await harness.Run("status", "--verbose");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBe("refused  home  The list of snapshots of restic is not understood.\ndetail   home  credentials: credential file\n");
    }

    [Fact]
    public async Task A_detail_is_one_line_whatever_it_holds()
    {
        // Arrange
        using InvariantStringWriter output = new();
        BackupFinding finding = new("home", BackupVerdict.Passed, "Current.", ["path: /a\npassed   other  forged\u001b[2J\r\n"]);

        // Act
        await BackupsCommandLine.Report(output, [finding]);

        // Assert
        output.ToString().ShouldBe("passed   home  Current.\ndetail   home  path: /a\\u000Apassed   other  forged\\u001B[2J\\u000D\\u000A\n");
    }

    [LinuxFact]
    public async Task Local_credentials_leave_a_machine_without_them_refused_and_never_start_the_vault()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteFleet();

        // Act
        var run = await harness.Run("status", "--fleet", "--local-env");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldContain("refused  desktop  No readable credential file", StringComparison.Ordinal);
        run.Output.ShouldContain("passed   laptop", StringComparison.Ordinal);
        harness.Runner.Runs.Any(static process => process.FileName == Vault).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_restore_proof_of_a_machine_uses_the_vault_unless_local_credentials_are_asked_for(bool isLocal)
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteFleet();
        string[] options = isLocal ? ["--local-env"] : [];

        // Act
        var run = await harness.Run(["restore-proof", "laptop", "--fleet", .. options]);

        // Assert
        run.ShouldSucceed();
        harness.Runner.Runs.Any(static process => process.FileName == Vault).ShouldBe(!isLocal);
    }

    [Theory]
    [InlineData("status", "--local-env")]
    [InlineData("restore-proof", "home", "--local-env")]
    public async Task Local_credentials_are_an_option_of_the_fleet_only(params string[] arguments)
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run(arguments);

        // Assert
        run.ShouldFail(1, "--local-env needs --fleet.");
        harness.Runner.Runs.ShouldBeEmpty();
    }
}
