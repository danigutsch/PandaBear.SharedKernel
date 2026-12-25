using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks that a session ends for the right reason, and keeps what happened until then.</summary>
public sealed class AgentFailureTests
{
    [Fact]
    public async Task A_refusal_without_a_reason_to_stop_is_not_completed()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new ErrorContent("I cannot help.") { ErrorCode = "Refusal" });

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Refused);
    }

    [Fact]
    public async Task An_error_in_place_of_an_answer_is_a_failure()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new ErrorContent("The server is busy."));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The model answered with an error: The server is busy.");
        session.Log.Entries[^1].Text.ShouldBe("Failed");
    }

    [Fact]
    public async Task Work_that_ends_after_the_time_is_up_is_still_kept()
    {
        // Arrange
        var session = new TestSession();
        session.Echo = text =>
        {
            session.Clock.Advance(TimeSpan.FromHours(2));
            return text;
        };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.TimeLimit);
        session.Log.Kinds.TakeLast(3).ShouldBe([AgentEventKind.ToolCall, AgentEventKind.ToolResult, AgentEventKind.End]);
        session.Log.Entries.Select(static entry => entry.Number).ShouldBe([1, 2, 3, 4, 5, 6]);
        session.Model.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_answer_that_comes_after_the_time_is_up_is_still_kept()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(_ =>
        {
            session.Clock.Advance(TimeSpan.FromHours(2));
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Late.")));
        });

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.TimeLimit);
        session.Log.Of(AgentEventKind.Answer).ShouldHaveSingleItem().Text.ShouldBe("Late.");
    }

    [Fact]
    public async Task A_model_that_wraps_the_end_of_the_time_has_not_failed()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(_ =>
        {
            session.Clock.Advance(TimeSpan.FromHours(2));
            throw new HttpRequestException("The request ended.", new OperationCanceledException());
        });

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.TimeLimit);
    }

    [Fact]
    public async Task A_record_that_breaks_does_not_hide_why_the_session_ended()
    {
        // Arrange
        var session = new TestSession();
        session.Log.Before = static entry =>
        {
            if (entry.Kind is AgentEventKind.Error)
            {
                throw new IOException("The disk is full.");
            }
        };
        session.Model.Does(static _ => throw new HttpRequestException("No model."));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<AggregateException>();

        // Assert
        exception.InnerExceptions.Select(static inner => inner.Message).ShouldBe(["No model.", "The disk is full."]);
    }

    [Fact]
    public async Task Arguments_that_are_no_text_are_kept_and_refused()
    {
        // Arrange
        using var files = new TestFiles();
        using var json = JsonDocument.Parse("""{"text":"a\ud83d"}""");
        var session = new TestSession();
        session.Assignment = session.Assignment with { Tools = AgentTools.ForChanging(files.Workspace) };
        session.Model
            .Answers(
                ScriptedModel.Call("1", "write_file", new() { ["path"] = "a.txt", ["text"] = "a\ud83d" }),
                ScriptedModel.Call("2", "write_file", new() { ["path"] = "b.txt", ["text"] = json.RootElement.GetProperty("text") }))
            .Answers(new TextContent("Done."));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
        session.Log.Of(AgentEventKind.ToolCall).Count.ShouldBe(2);
        session.Log.Of(AgentEventKind.ToolCall).ShouldContain(static entry => entry.Text == "(The arguments are not valid text.)");
        session.Log.Of(AgentEventKind.ToolResult).ShouldAllSatisfy(static entry => entry.IsError.ShouldBeTrue());
        Directory.GetFiles(files.Root).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_call_whose_arguments_could_not_be_read_does_not_run()
    {
        // Arrange
        var ran = false;
        var session = new TestSession
        {
            Echo = text =>
            {
                ran = true;
                return text;
            },
        };
        var call = new FunctionCallContent("1", "echo", new Dictionary<string, object?> { ["text"] = "hi" }) { Exception = new JsonException("Broken.") };
        session.Model.Answers(call).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        ran.ShouldBeFalse();
        session.Model.LastResults.ShouldBe(["Error: The arguments are not valid JSON."]);
        session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem().IsError.ShouldBeTrue();
    }

    [Fact]
    public async Task A_tool_that_waits_for_an_approval_is_refused()
    {
        // Arrange
        var session = new TestSession();
        session.Assignment = session.Assignment with { Tools = [new ApprovalRequiredAIFunction(AIFunctionFactory.Create(static () => "x", "ask"))] };
        Func<Task> run = async () => await session.Run();

        // Act, Assert
        var exception = await run.ShouldThrow<ArgumentException>();
        exception.Message.ShouldStartWith("The tool 'ask' waits for an approval, and nobody is there to give it.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tool_can_answer_with_content()
    {
        // Arrange
        var session = new TestSession();
        session.Assignment = session.Assignment with
        {
            Tools =
            [
                AIFunctionFactory.Create(
                    static () => "x",
                    new AIFunctionFactoryOptions { Name = "parts", MarshalResult = static (_, _, _) => ValueTask.FromResult<object?>(new AIContent[] { new TextContent("one"), new DataContent(new byte[] { 1 }, "image/png"), new TextContent("two") }) }),
            ],
        };
        session.Model.Answers(ScriptedModel.Call("1", "parts")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Model.LastResults.ShouldBe(["one\n(DataContent is not shown)\ntwo"]);
    }

    [Fact]
    public async Task Other_parts_of_an_answer_are_named_in_the_record()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new DataContent(new byte[] { 1 }, "image/png"), new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.Answer).Select(static entry => entry.Text).ShouldBe(["(DataContent is not shown)", "Done."]);
    }

    [Fact]
    public async Task Calls_with_the_same_identifier_are_all_kept()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(TestSession.Call(""), ScriptedModel.Call("", "nope")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.ToolResult).Select(static entry => (entry.Tool, entry.IsError)).ShouldBe([("echo", false), ("nope", true)]);
    }

    [Fact]
    public async Task A_model_that_gives_up_by_itself_has_not_reached_the_time_limit()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(static _ => throw new TaskCanceledException("The connection was closed."));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<TaskCanceledException>();

        // Assert
        exception.Message.ShouldBe("The connection was closed.");
        session.Log.Entries[^1].Text.ShouldBe("Failed");
    }
}
