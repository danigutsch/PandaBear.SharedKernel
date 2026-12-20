using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks how a session goes on, how it ends, and what is kept of it.</summary>
public sealed class AgentRunnerTests
{
    [Fact]
    public async Task The_agent_uses_its_tools_until_it_answers()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(TestSession.Call("1", "first"), TestSession.Call("2", "second")).Answers(new TextContent("All done."));

        // Act
        var result = await session.Run();

        // Assert
        result.ShouldBe(new AgentResult(AgentOutcome.Completed, "All done.", 2, 200, 20));
        session.Model.LastResults.ShouldBe(["first", "second"]);
        session.Model.Requests[0].ShouldHaveSingleItem().Text.ShouldBe("Do it.");
        session.Model.Options.ShouldAllSatisfy(static options => options.ShouldNotBeNull().Instructions.ShouldBe("Be careful."));
        session.Model.Options[0].ShouldNotBeNull().Tools.ShouldNotBeNull().ShouldHaveSingleItem().Name.ShouldBe("echo");
    }

    [Fact]
    public async Task Every_step_is_kept_in_order()
    {
        // Arrange
        var session = new TestSession();
        session.Echo = text =>
        {
            session.Clock.Advance(TimeSpan.FromSeconds(2));
            return text;
        };
        session.Model
            .Does(_ =>
            {
                session.Clock.Advance(TimeSpan.FromSeconds(3));
                var message = new ChatMessage(ChatRole.Assistant, [new TextReasoningContent("I think."), new TextContent("I look."), TestSession.Call("7", "a\"b")]);
                return Task.FromResult(new ChatResponse(message) { ModelId = "scripted-1", Usage = new UsageDetails { InputTokenCount = 5, OutputTokenCount = 6 } });
            })
            .Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var start = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);
        session.Log.Entries.ShouldBe(
        [
            new AgentEvent(1, start, AgentEventKind.Instructions, "Be careful."),
            new AgentEvent(2, start, AgentEventKind.Prompt, "Do it."),
            new AgentEvent(3, start.AddSeconds(3), AgentEventKind.ModelCall, "") { Model = "scripted-1", InputTokens = 5, OutputTokens = 6, Duration = TimeSpan.FromSeconds(3) },
            new AgentEvent(4, start.AddSeconds(3), AgentEventKind.Reasoning, "I think."),
            new AgentEvent(5, start.AddSeconds(3), AgentEventKind.Answer, "I look."),
            new AgentEvent(6, start.AddSeconds(3), AgentEventKind.ToolCall, """{"text":"a\"b"}""") { Tool = "echo", CallId = "7" },
            new AgentEvent(7, start.AddSeconds(5), AgentEventKind.ToolResult, "a\"b") { Tool = "echo", CallId = "7", Duration = TimeSpan.FromSeconds(2) },
            new AgentEvent(8, start.AddSeconds(5), AgentEventKind.ModelCall, "") { Model = "scripted-1", InputTokens = 100, OutputTokens = 10, Duration = TimeSpan.Zero },
            new AgentEvent(9, start.AddSeconds(5), AgentEventKind.Answer, "Done."),
            new AgentEvent(10, start.AddSeconds(5), AgentEventKind.End, "Completed"),
        ]);
    }

    [Fact]
    public async Task A_step_is_kept_before_the_next_one_starts()
    {
        // Arrange
        var session = new TestSession();
        var kept = new List<int>();
        session.Echo = text =>
        {
            kept.Add(session.Log.Entries.Count);
            return text;
        };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        kept.ShouldBe([4]);
        session.Log.Entries[3].Kind.ShouldBe(AgentEventKind.ToolCall);
    }

    [Fact]
    public async Task A_session_without_a_record_does_not_go_on()
    {
        // Arrange
        var session = new TestSession();
        session.Log.Before = static entry =>
        {
            if (entry.Kind is AgentEventKind.ToolCall)
            {
                throw new InvalidOperationException("disk full");
            }
        };
        var calls = 0;
        session.Echo = text =>
        {
            calls++;
            return text;
        };
        session.Model.Answers(TestSession.Call("1"));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("disk full");
        calls.ShouldBe(0);
    }

    [Fact]
    public async Task The_limit_of_rounds_ends_the_session_and_is_reported()
    {
        // Arrange
        var session = new TestSession();
        session.Assignment = session.Assignment with { Limits = new AgentLimits { Rounds = 2 } };
        session.Model.Answers(new TextContent("Looking."), TestSession.Call("1")).Answers(TestSession.Call("2"));

        // Act
        var result = await session.Run();

        // Assert
        result.ShouldBe(new AgentResult(AgentOutcome.RoundLimit, "", 2, 200, 20));
        session.Log.Entries[^1].Text.ShouldBe("RoundLimit");
        (session.Log.Entries[^2].Kind, session.Log.Entries[^2].CallId).ShouldBe((AgentEventKind.ToolResult, "2"));
    }

    [Fact]
    public async Task The_limit_of_tokens_counts_all_rounds()
    {
        // Arrange
        var session = new TestSession();
        session.Assignment = session.Assignment with { Limits = new AgentLimits { Tokens = 220 } };
        session.Model.Answers(TestSession.Call("1")).Answers(TestSession.Call("2"));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.TokenLimit);
        result.Rounds.ShouldBe(2);
    }

    [Fact]
    public async Task The_limit_of_time_stops_a_model_that_is_still_answering()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(async ct =>
        {
            session.Clock.Advance(TimeSpan.FromHours(2));
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("It was not stopped.");
        });

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.TimeLimit);
        session.Log.Entries[^1].Text.ShouldBe("TimeLimit");
    }

    [Fact]
    public async Task A_canceled_session_keeps_its_end()
    {
        // Arrange
        var session = new TestSession();
        using var cancel = new CancellationTokenSource();
        session.Model.Does(async ct =>
        {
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
    public async Task A_refused_call_is_explained_to_the_model()
    {
        // Arrange
        var session = new TestSession { Echo = static _ => throw new AgentToolException("Use another path.") };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
        session.Model.LastResults.ShouldBe(["Error: Use another path."]);
        var entry = session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem();
        entry.IsError.ShouldBeTrue();
        entry.Text.ShouldBe("Error: Use another path.");
    }

    [Fact]
    public async Task Wrong_arguments_and_unknown_tools_are_explained_to_the_model()
    {
        // Arrange
        var session = new TestSession();
        session.Model
            .Answers(ScriptedModel.Call("1", "echo"), ScriptedModel.Call("2", "echo", new() { ["text"] = JsonSerializer.SerializeToElement(1) }), ScriptedModel.Call("3", "nope"))
            .Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Model.LastResults.Count.ShouldBe(3);
        session.Model.LastResults.ShouldAllSatisfy(static result => result.ShouldNotBeNull().ShouldStartWith("Error: ", StringComparison.Ordinal));
        session.Log.Entries.Where(static entry => entry.Kind is AgentEventKind.ToolResult).Select(static entry => (entry.CallId, entry.Tool, entry.IsError))
            .ShouldBe([("1", "echo", true), ("2", "echo", true), ("3", "nope", true)]);
    }

    [Fact]
    public async Task A_provider_can_use_an_identifier_again_in_the_next_round()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(TestSession.Call("1")).Answers(ScriptedModel.Call("1", "nope")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.ToolResult).Select(static entry => (entry.Tool, entry.IsError)).ShouldBe([("echo", false), ("nope", true)]);
    }

    [Fact]
    public async Task Calls_that_fail_again_and_again_end_the_session()
    {
        // Arrange
        var session = new TestSession { Echo = static text => text == "good" ? text : throw new AgentToolException("No.") };
        session.Assignment = session.Assignment with { Limits = new AgentLimits { FailedCalls = 3 } };
        session.Model
            .Answers(TestSession.Call("1"), TestSession.Call("2"), TestSession.Call("3", "good"))
            .Answers(TestSession.Call("4"), ScriptedModel.Call("5", "nope"))
            .Answers(TestSession.Call("6"), TestSession.Call("7"));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.RepeatedErrors);
        session.Log.Entries.Last(static entry => entry.Kind is AgentEventKind.ToolResult).CallId.ShouldBe("6");
    }

    [Fact]
    public async Task A_tool_that_breaks_ends_the_session_with_its_error()
    {
        // Arrange
        var session = new TestSession { Echo = static _ => throw new InvalidOperationException("Podman is missing.") };
        session.Model.Answers(TestSession.Call("1"), TestSession.Call("2"));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Podman is missing.");
        session.Log.Entries.TakeLast(2).Select(static entry => (entry.Kind, entry.Text)).ShouldBe([(AgentEventKind.Error, "InvalidOperationException: Podman is missing."), (AgentEventKind.End, "Failed")]);
        session.Model.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_model_that_fails_ends_the_session_with_its_error()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(static _ => throw new HttpRequestException("No model."));
        Func<Task> run = async () => await session.Run();

        // Act
        await run.ShouldThrow<HttpRequestException>();

        // Assert
        session.Log.Kinds.ShouldBe([AgentEventKind.Instructions, AgentEventKind.Prompt, AgentEventKind.Error, AgentEventKind.End]);
    }

    [Theory]
    [InlineData("length", AgentOutcome.CutOff)]
    [InlineData("content_filter", AgentOutcome.Refused)]
    public async Task An_answer_that_is_not_whole_is_not_completed(string reason, AgentOutcome expected)
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new ChatFinishReason(reason), new TextContent("I would"));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(expected);
        result.Answer.ShouldBe("I would");
    }

    [Fact]
    public async Task A_model_that_does_not_count_tokens_is_still_recorded()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Does(static _ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Done."))));

        // Act
        var result = await session.Run();

        // Assert
        result.ShouldBe(new AgentResult(AgentOutcome.Completed, "Done.", 1, 0, 0));
        (session.Log.Entries[2].InputTokens, session.Log.Entries[2].OutputTokens).ShouldBe((null, null));
    }

    [Fact]
    public async Task Two_sessions_of_one_runner_do_not_share_anything()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new TextContent("One.")).Answers(new TextContent("Two."));
        var runner = new AgentRunner(session.Model, session.Clock);
        var second = new MemoryLog();

        // Act
        await runner.Run(session.Assignment, session.Log, TestContext.Current.CancellationToken);
        var result = await runner.Run(session.Assignment, second, TestContext.Current.CancellationToken);

        // Assert
        result.Rounds.ShouldBe(1);
        second.Entries[0].Number.ShouldBe(1);
        session.Model.Requests[1].ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Limits_that_allow_nothing_are_refused()
    {
        // Arrange
        AgentLimits[] wrong = [new() { Rounds = 0 }, new() { Tokens = 0 }, new() { Time = TimeSpan.Zero }, new() { Time = TimeSpan.MaxValue }, new() { FailedCalls = 0 }];

        foreach (var limits in wrong)
        {
            var session = new TestSession();
            session.Assignment = session.Assignment with { Limits = limits };
            Func<Task> run = async () => await session.Run();

            // Act and assert
            await run.ShouldThrow<ArgumentException>();
            session.Log.Entries.ShouldBeEmpty();
        }
    }
}
