using System.CommandLine.Help;
using System.CommandLine.Parsing;
using SharedKernel.UmamiRetention.Tool;

namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>Checks the command line without a database.</summary>
public sealed class UmamiRetentionCommandLineTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task A_missing_connection_string_exits_2_and_names_both_ways_to_give_it(string? value)
    {
        // Act
        var run = await RetentionCommand.Run(value, TimeProvider.System, "run", "--row-months", "13");

        // Assert
        run.ShouldFail(2, "UMAMI_RETENTION_CONNECTION_STRING");
        run.Error.ShouldContain("--connection-file", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=localhost;Password=secret;canary")]
    [InlineData("postgresql://umami:canary@localhost/umami")]
    [InlineData("Host=localhost;Port=canary")]
    public async Task A_malformed_connection_string_exits_2_without_repeating_it(string value)
    {
        // Act
        var run = await RetentionCommand.Run(value, TimeProvider.System, "run", "--row-months", "13");

        // Assert
        run.ShouldFail(2, "not an Npgsql connection string");
        run.Error.ShouldNotContain("canary", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_connection_file_exits_2()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        var run = await RetentionCommand.Run(null, TimeProvider.System, "run", "--row-months", "13", "--connection-file", Path.Join(directory.Path, "missing"));

        // Assert
        run.ShouldFail(2, "missing");
    }

    [Theory]
    [InlineData("run")]
    [InlineData("run", "--row-months", "0")]
    [InlineData("run", "--row-months", "13", "--minimum-visitors", "1")]
    [InlineData("run", "--row-months", "13", "--batch-rows", "0")]
    public async Task An_invalid_command_line_exits_1(params string[] arguments)
    {
        // Act
        var run = await RetentionCommand.Run(null, TimeProvider.System, arguments);

        // Assert
        run.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Every_readme_command_line_parses_to_the_command()
    {
        // Arrange
        var root = UmamiRetentionCommandLine.Create(static _ => null, TimeProvider.System);
        var readme = File.ReadAllText(Path.Join(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.UmamiRetention.Tool", "README.md"));
        var commandLines = ReadmeCommandLines.Find(readme, "umami-retention").ToArray();

        // Act
        var failures = commandLines
            .Select(commandLine => (CommandLine: commandLine, Result: root.Parse(CommandLineParser.SplitCommandLine(commandLine).ToArray())))
            .Where(static entry => entry.Result.Errors.Count > 0
                || (entry.Result.Action is not HelpAction && !ReferenceEquals(entry.Result.Action, entry.Result.CommandResult.Command.Action)))
            .Select(static entry => entry.CommandLine)
            .ToArray();

        // Assert
        commandLines.ShouldNotBeEmpty();
        failures.ShouldBeEmpty();
    }
}
