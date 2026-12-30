using System.CommandLine.Help;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards the command lines that the README documents.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class DocumentedCommandLinesTests
{
    [Fact]
    public void Every_readme_command_line_parses_to_a_tool_command()
    {
        // Arrange
        var root = ForgeCommandLine.Create(Path.GetTempPath(), ForgeToolServices.CreateDefault());
        var commandLines = DocumentedCommandLines.Find(DocumentedCommandLines.ReadToolReadme());

        // Act
        var failures = commandLines
            .Select(commandLine => (CommandLine: commandLine, Result: root.Parse(DocumentedCommandLines.Arguments(commandLine))))
            .Where(static entry => entry.Result.Errors.Count > 0
                || (entry.Result.Action is not HelpAction
                    && !ReferenceEquals(entry.Result.Action, entry.Result.CommandResult.Command.Action)))
            .Select(static entry => entry.CommandLine + " => " + string.Join("; ", entry.Result.Errors.Select(static error => error.Message)))
            .ToArray();

        // Assert
        commandLines.ShouldHaveCount(9);
        failures.ShouldBeEmpty();
    }
}
