using System.CommandLine;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests which commands take <c>--skip-access-check</c>, and that it changes nothing outside Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class AccessCheckOptionTests
{
    [Theory]
    [InlineData("converge plan --skip-access-check", false)]
    [InlineData("converge apply --skip-access-check", false)]
    [InlineData("private-files plan --skip-access-check", false)]
    [InlineData("private-files status --revision 1 --skip-access-check", false)]
    [InlineData("hyperv-firewall plan --distribution Example --skip-access-check", false)]
    [InlineData("ufw plan --skip-access-check", false)]
    [InlineData("power plan --skip-access-check", true)]
    [InlineData("home-files plan --skip-access-check", true)]
    [InlineData("engine client plan --skip-access-check", true)]
    public async Task A_command_that_starts_a_declared_program_or_can_run_elevated_does_not_take_the_option(string commandLine, bool isElevated)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(commandLine);
        using WorkstationHarness harness = new(string.Empty) { IsWindows = true, IsElevated = isElevated };

        // Act
        var run = await harness.Run(commandLine.Split(' '));

        // Assert
        run.ExitCode.ShouldNotBe(ToolExitCodes.Success);
        run.Error.ShouldContain("Unrecognized command or argument '--skip-access-check'", StringComparison.Ordinal);
        harness.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, new[] { "engine client apply", "engine client plan", "home-files apply", "home-files plan", "power apply", "power plan" })]
    [InlineData(true, new string[0])]
    public void Only_three_commands_take_the_option_and_none_does_in_an_elevated_process(bool isElevated, string[] expected)
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { IsWindows = true, IsElevated = isElevated };
        List<string> taking = [];
        Stack<(Command Command, string Path)> open = new([(harness.CommandLine(), string.Empty)]);

        // Act
        while (open.TryPop(out var next))
        {
            if (next.Command.Options.Any(static option => option.Name == "--skip-access-check"))
            {
                taking.Add(next.Path);
            }

            foreach (var child in next.Command.Subcommands)
            {
                open.Push((child, (next.Path + " " + child.Name).TrimStart()));
            }
        }

        // Assert
        taking.Order(StringComparer.Ordinal).ToArray().ShouldBe(expected);
    }

    [UnixTheory]
    [InlineData("home-files plan --skip-access-check")]
    [InlineData("engine client plan --skip-access-check")]
    [InlineData("power plan --skip-access-check")]
    public async Task The_option_is_refused_outside_windows_so_that_no_caller_believes_the_check_was_skipped(string commandLine)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(commandLine);
        using WorkstationHarness harness = new(string.Empty);

        // Act
        var run = await harness.Run(commandLine.Split(' '));

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--skip-access-check applies only on Windows. On this system the check always runs.");
    }
}
