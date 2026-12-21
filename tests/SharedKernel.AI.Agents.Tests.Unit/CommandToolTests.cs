namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks the tool that runs commands.</summary>
public sealed class CommandToolTests
{
    [Fact]
    public async Task The_model_reads_that_a_command_was_stopped_at_the_disk_limit()
    {
        // Arrange
        var sandbox = new FakeSandbox(_ => FakeSandbox.Result(null, "", "", false) with { DiskLimitReached = true });
        var tool = AgentTools.ForCommands(sandbox, FakeSandbox.Shell);

        // Act
        var answer = await tool.InvokeAsync(new() { ["command"] = "make" }, TestContext.Current.CancellationToken);

        // Assert
        answer.ShouldBe("Stopped, because its files took more than 17179869184 bytes or the disk ran out of space. Remove what is not needed.");
    }

    [Theory]
    [InlineData(0, "built\n", "", false, "Exit code 0.\nOutput:\nbuilt")]
    [InlineData(2, "", "broken\n", false, "Exit code 2.\nErrors:\nbroken")]
    [InlineData(1, "end\n", "broken", true, "Exit code 1.\nOutput (only the end):\nend\nErrors:\nbroken")]
    [InlineData(null, "", "", false, "Stopped, because it took longer than 600 seconds.")]
    public async Task The_model_reads_how_a_command_ended(int? exitCode, string output, string error, bool isShortened, string expected)
    {
        // Arrange
        var sandbox = new FakeSandbox(_ => FakeSandbox.Result(exitCode, output, error, isShortened));
        var tool = AgentTools.ForCommands(sandbox, FakeSandbox.Shell);

        // Act
        var answer = await tool.InvokeAsync(new() { ["command"] = "make | tail" }, TestContext.Current.CancellationToken);

        // Assert
        answer.ShouldBe(expected);
        tool.Name.ShouldBe("run_command");
        var command = sandbox.Commands.ShouldHaveSingleItem();
        command.Arguments.ShouldBe(["sh", "-c", "make | tail"]);
        command.Workspace.ShouldBe(FakeSandbox.Shell.Workspace);
    }

    [Fact]
    public async Task A_mistake_in_the_settings_is_not_blamed_on_the_model()
    {
        // Arrange
        var session = new TestSession();
        var sandbox = new FakeSandbox(static _ => throw new ArgumentException("The image must be pinned."));
        session.Assignment = session.Assignment with { Tools = [AgentTools.ForCommands(sandbox, FakeSandbox.Shell)] };
        session.Model.Answers(ScriptedModel.Call("1", "run_command", new() { ["command"] = "ls" }));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The sandbox is not set up correctly: The image must be pinned.");
    }

    [Theory]
    [InlineData(" ", "The command is empty.")]
    [InlineData("a\0b", "The command has a null character.")]
    [InlineData("long", "The command is longer than 120 KiB. Write the text to a file first.")]
    public async Task A_command_that_cannot_run_is_refused(string text, string expected)
    {
        // Arrange
        text = text == "long" ? new string('\u00e9', 61_440) : text;
        var sandbox = new FakeSandbox();
        Func<Task> call = async () => await AgentTools.ForCommands(sandbox, FakeSandbox.Shell).InvokeAsync(new() { ["command"] = text }, TestContext.Current.CancellationToken);

        // Act
        var exception = await call.ShouldThrow<AgentToolException>();

        // Assert
        exception.Message.ShouldBe(expected);
        sandbox.Commands.ShouldBeEmpty();
    }
}
