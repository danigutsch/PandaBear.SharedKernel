using System.CommandLine.Help;
using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests that the tool README documents only command lines and a configuration that the tool accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "DocumentedCommandLines")]
public sealed class DocumentedCommandLinesTests
{
    [Fact]
    public void Every_readme_command_line_parses_to_a_tool_command()
    {
        // Arrange
        var root = BackupsCommandLine.Create(Path.GetTempPath(), BackupsHost.Current());
        var commandLines = ToolReadme.CommandLines();

        // Act
        var failures = commandLines
            .Select(commandLine => (CommandLine: commandLine, Result: root.Parse(ToolReadme.Arguments(commandLine))))
            .Where(static entry => entry.Result.Errors.Count > 0
                || (entry.Result.Action is not HelpAction && !ReferenceEquals(entry.Result.Action, entry.Result.CommandResult.Command.Action)))
            .Select(static entry => entry.CommandLine + " => " + string.Join("; ", entry.Result.Errors.Select(static error => error.Message)))
            .ToArray();

        // Assert
        commandLines.ShouldNotBeEmpty();
        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_configuration_of_the_readme_is_valid()
    {
        // Arrange
        using TemporaryDirectory root = new();
        var example = ToolReadme.Read().Split("```json\n")[1].Split("```")[0];
        Directory.CreateDirectory(Path.Combine(root.Path, ".config"));
        await File.WriteAllTextAsync(Path.Combine(root.Path, BackupsConfiguration.RelativePath), example, TestContext.Current.CancellationToken);

        // Act
        var configuration = await BackupsConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Restic.ShouldNotBeNull();
        configuration.Sources.ShouldNotBeEmpty();
        configuration.Fleet.ShouldNotBeNull();
        configuration.WindowsTask.ShouldNotBeNull().Vault.ShouldNotBeNull();
    }

    [Fact]
    public async Task The_catalog_of_the_readme_agrees_with_its_configuration()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using TemporaryDirectory root = new();
        ToolReadme.WriteExamples(root.Path);
        var configuration = await BackupsConfiguration.Read(root.Path, token);
        var catalog = await BackupCatalog.Read(root.Path, token);

        // Act
        var findings = await catalog.Check(root.Path, configuration, token);

        // Assert
        findings.ShouldBe([new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups.")]);
    }

    [Fact]
    public async Task The_inventory_of_the_readme_agrees_with_its_catalog()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using TemporaryDirectory root = new();
        ToolReadme.WriteExamples(root.Path);
        var configuration = await BackupsConfiguration.Read(root.Path, token);
        var catalog = await BackupCatalog.Read(root.Path, token);
        using MemoryStream inventory = new(System.Text.Encoding.UTF8.GetBytes(ToolReadme.Read().Split("### Private inventory\n")[1].Split("```json\n")[1].Split("```")[0]));

        // Act
        var joined = await catalog.AddInventory(inventory, token);
        var findings = await joined.Check(root.Path, configuration, token);

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
        joined.Describe("android", "Authenticator").ShouldContain(new KeyValuePair<string, string>("seeding.method", "artifact"));
    }
}
