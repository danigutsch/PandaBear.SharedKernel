using System.CommandLine.Help;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>Tests that the tool README documents only command lines and a configuration that the tool accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "DocumentedCommandLines")]
public sealed class DocumentedCommandLinesTests
{
    [Fact]
    public void Every_readme_command_line_parses_to_a_tool_command()
    {
        // Arrange
        var root = PhoneCommandLine.Create(Path.GetTempPath(), PhoneHost.Current());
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
    public async Task The_configuration_of_the_readme_is_valid_and_shows_the_defaults()
    {
        // Arrange
        using TemporaryDirectory root = new();
        var example = ToolReadme.Read().Split("```json\n")[1].Split("```")[0];
        Directory.CreateDirectory(Path.Combine(root.Path, ".config"));
        await File.WriteAllTextAsync(Path.Combine(root.Path, PhoneConfiguration.RelativePath), example, TestContext.Current.CancellationToken);

        // Act
        var configuration = await PhoneConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        ObtainiumSettings documented = configuration.Obtainium with { DeclarationDocument = null, ExportDocument = null, ExactRecipients = null, SameAudienceDocuments = null };
        documented.ShouldBe(new ObtainiumSettings());
        configuration.Releases.ShouldBe(new ReleaseSettings());
        configuration.Packages.Protected.ShouldHaveSingleItem();
        configuration.Captures.ShouldHaveSingleItem();
    }
}
