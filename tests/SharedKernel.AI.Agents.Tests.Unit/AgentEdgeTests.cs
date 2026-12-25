using System.Runtime.Versioning;
using Microsoft.Extensions.AI;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Tests the values at the edge of each limit, and the texts a model or a reader of the record relies on.</summary>
public sealed class AgentEdgeTests
{
    [Fact]
    public async Task Instructions_of_exactly_the_limit_are_included()
    {
        // Arrange
        var text = new string('a', 64 * 1024);
        using var files = new TestFiles().Add("AGENTS.md", text);

        // Act
        var instructions = await AgentInstructions.Read(files.Root, TestContext.Current.CancellationToken);

        // Assert
        instructions.ShouldEndWith(text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_without_a_message_is_an_empty_answer()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(static _ => Task.FromResult(new ChatResponse()));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
        result.Answer.ShouldBe("");
    }

    [Fact]
    public async Task A_session_may_take_a_whole_day()
    {
        // Arrange
        var session = new TestSession();
        session.Assignment = session.Assignment with { Limits = new AgentLimits { Time = TimeSpan.FromDays(1) } };
        session.Model.Answers(new TextContent("Done."));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
    }

    [Fact]
    public async Task A_session_that_is_canceled_after_its_time_is_up_is_canceled()
    {
        // Arrange
        var session = new TestSession();
        using var cancel = new CancellationTokenSource();
        session.Model.Does(async ct =>
        {
            session.Clock.Advance(TimeSpan.FromHours(2));
            await cancel.CancelAsync();
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("It was not canceled.");
        });
        Func<Task> run = async () => await session.Run(cancel.Token);

        // Act
        await run.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        (session.Log.Entries[^1].Kind, session.Log.Entries[^1].Text).ShouldBe((AgentEventKind.End, "Canceled"));
    }

    [Fact]
    public void An_exception_without_a_message_says_what_happened()
    {
        // Act
        var stop = new AgentStopException();
        var refusal = new AgentToolException();

        // Assert
        stop.Message.ShouldBe("The session ends here.");
        refusal.Message.ShouldBe("The tool refused the call.");
    }

    [Fact]
    public async Task A_tool_gets_the_context_of_its_call()
    {
        // Arrange
        var tool = AgentTool.Create((AIFunctionArguments arguments) => arguments.Context?["caller"]?.ToString() ?? "nobody", "who", "Names the caller.");
        var arguments = new AIFunctionArguments { Context = new Dictionary<object, object?> { ["caller"] = "the loop" } };

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe("the loop");
    }

    [Fact]
    public void Every_tool_is_described_to_the_model()
    {
        // Arrange
        using var files = new TestFiles();

        // Act
        AIFunction[] tools = [.. AgentTools.ForReading(files.Workspace), .. AgentTools.ForChanging(files.Workspace), AgentTools.ForCommands(new FakeSandbox(), FakeSandbox.Shell)];

        // Assert
        tools.Length.ShouldBe(7);
        tools.ShouldAllSatisfy(static tool => string.IsNullOrWhiteSpace(tool.Description).ShouldBeFalse(tool.Name));
    }

    [Fact]
    public void Build_output_and_the_data_of_git_are_hidden_unless_the_caller_says_otherwise()
    {
        // Arrange
        using var files = new TestFiles();

        // Act
        var hidden = files.Workspace.HiddenDirectories.ToArray();

        // Assert
        hidden.ShouldBe([".git", "bin", "node_modules", "obj"]);
    }

    [Fact]
    public async Task A_command_of_exactly_the_limit_runs()
    {
        // Arrange
        var sandbox = new FakeSandbox();
        var shellBytes = FakeSandbox.Shell.Arguments.Sum(static argument => argument.Length);
        var command = new string('a', (120 * 1024) - shellBytes);

        // Act
        var result = await AgentTools.ForCommands(sandbox, FakeSandbox.Shell).InvokeAsync(new() { ["command"] = command }, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeOfType<string>().ShouldStartWith("Exit code 0.", StringComparison.Ordinal);
        sandbox.Commands.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Results_the_loop_gave_itself_are_kept_in_the_order_of_the_calls()
    {
        // Arrange
        var log = new MemoryLog();
        using var model = new ScriptedModel().Answers(new TextContent("Done."));
        using var client = new SessionClient(model, new SessionProgress(new AgentLimits(), log, TimeProvider.System));
        ChatMessage[] messages =
        [
            new(ChatRole.Assistant, [ScriptedModel.Call("1", "first"), ScriptedModel.Call("2", "second")]),
            new(ChatRole.Tool, [new FunctionResultContent("1", "There is no first.")]),
            new(ChatRole.Tool, [new FunctionResultContent("2", "There is no second.")]),
        ];

        // Act
        await client.GetResponseAsync(messages, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        log.Of(AgentEventKind.ToolResult).Select(static entry => (entry.CallId, entry.Tool)).ToArray().ShouldBe([("1", "first"), ("2", "second")]);
    }

    [Fact]
    public async Task An_identifier_of_an_earlier_round_does_not_hide_a_call_of_an_unknown_tool()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var log = new MemoryLog();
        using var model = new ScriptedModel().Answers(new TextContent("Go on.")).Answers(new TextContent("Done."));
        using var client = new SessionClient(model, new SessionProgress(new AgentLimits(), log, TimeProvider.System));
        var echo = AIFunctionFactory.Create(static (string text) => text, "echo", "Returns the text.");
        var answered = new FunctionInvocationContext { Function = echo, CallContent = TestSession.Call("1"), Arguments = new() { ["text"] = "hi" } };
        ChatMessage[] unknown =
        [
            new(ChatRole.Assistant, [ScriptedModel.Call("1", "unknown")]),
            new(ChatRole.Tool, [new FunctionResultContent("1", "There is no such tool.")]),
        ];

        // Act
        await client.Invoke(answered, ct);
        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Go on.")], cancellationToken: ct);
        await client.GetResponseAsync(unknown, cancellationToken: ct);

        // Assert
        var results = log.Of(AgentEventKind.ToolResult);
        results.Count.ShouldBe(2);
        (results[1].Tool, results[1].IsError, results[1].Text).ShouldBe(("unknown", true, "There is no such tool."));
    }

    [Fact]
    public async Task Empty_text_and_empty_reasoning_are_not_kept()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new TextReasoningContent(""), new TextContent(""));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
        session.Log.Of(AgentEventKind.Reasoning).ShouldBeEmpty();
        session.Log.Of(AgentEventKind.Answer).ShouldBeEmpty();
    }

    [Fact]
    public void Text_of_exactly_the_limit_is_kept_whole()
    {
        // Arrange
        var text = new string('a', 20_000);

        // Act
        var clean = SessionText.Clean(text);

        // Assert
        clean.ShouldBe(text);
    }

    [Theory]
    [InlineData("a\ud83d\ude00b", 2, 1)]
    [InlineData("ab\ud83d\ude00", 2, 2)]
    public void A_cut_never_splits_a_character(string text, int length, int expected)
    {
        // Act
        var boundary = SessionText.Boundary(text, length);

        // Assert
        boundary.ShouldBe(expected);
    }

    [Fact]
    public void A_length_that_reaches_the_end_of_the_text_is_no_cut()
    {
        // Arrange
        var text = "a" + (char)0xD83D;

        // Act
        var boundary = SessionText.Boundary(text, text.Length);

        // Assert
        boundary.ShouldBe(2);
    }

    [Fact]
    public void A_result_without_text_is_empty()
    {
        // Act
        var nothing = SessionText.Of(null);
        var noText = SessionText.Of(new NoText());

        // Assert
        nothing.ShouldBe("");
        noText.ShouldBe("");
    }

    [Fact]
    public async Task A_file_of_exactly_the_limit_is_written()
    {
        // Arrange
        using var files = new TestFiles();

        // Act
        var answer = await files.Call("write_file", new() { ["path"] = "a.txt", ["text"] = new string('x', 1024 * 1024) });

        // Assert
        answer.ShouldBe("Created 'a.txt'.");
        new FileInfo(files.At("a.txt")).Length.ShouldBe(1024 * 1024);
    }

    [Fact]
    public async Task Listing_stops_when_it_is_canceled_and_allows_exactly_the_limit()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "");
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        Action canceled = () => WorkspaceFiles.In(files.Workspace, files.Root, 3, cancel.Token);

        // Act
        var one = WorkspaceFiles.In(files.Workspace, files.Root, 1, TestContext.Current.CancellationToken);

        // Assert
        canceled.ShouldThrow<OperationCanceledException>();
        one.Files.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_list_of_exactly_the_limit_is_whole()
    {
        // Arrange
        using var files = new TestFiles();
        foreach (var number in Enumerable.Range(1000, 300))
        {
            files.Add($"{number}.txt", "");
        }

        // Act
        var list = await files.Call("list_files", []);

        // Assert
        list.Split('\n').Length.ShouldBe(300);
        list.ShouldEndWith("1299.txt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_last_line_and_a_line_of_exactly_the_limit_are_read_whole()
    {
        // Arrange
        var wide = new string('a', 1000);
        using var files = new TestFiles().Add("a.txt", "one\ntwo\n").Add("wide.txt", wide);

        // Act
        var last = await files.Call("read_file", new() { ["path"] = "a.txt", ["start"] = 2 });
        var line = await files.Call("read_file", new() { ["path"] = "wide.txt" });

        // Assert
        last.ShouldBe("2\ttwo");
        line.ShouldBe("1\t" + wide);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_file_that_cannot_be_deleted_is_explained_without_the_path_on_this_machine()
    {
        // Arrange
        using var files = new TestFiles().Add("locked/a.txt", "x");
        File.SetUnixFileMode(files.At("locked"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

        // Act
        var refusal = await files.Refusal("delete_file", new() { ["path"] = "locked/a.txt" });
        File.SetUnixFileMode(files.At("locked"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Assert
        refusal.ShouldBe("'locked/a.txt' cannot be deleted.");
    }
}
