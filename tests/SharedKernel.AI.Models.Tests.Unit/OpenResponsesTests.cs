using System.Text.Json;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks requests and answers in the Open Responses format.</summary>
public sealed class OpenResponsesTests
{
    /// <summary>The whole conversation travels with every request and nothing is stored.</summary>
    [Fact]
    public async Task A_request_holds_the_conversation_and_the_tools()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);

        // Act
        await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, Conversations.WithToolResult, Conversations.WithTool, TestContext.Current.CancellationToken);

        // Assert
        var request = handler.LastRequest.ShouldNotBeNull();
        request.Method.ShouldBe(HttpMethod.Post);
        request.Message.RequestUri.ShouldBe(new Uri("https://models.example/v1/responses"));
        request.Message.Headers.Authorization.ShouldNotBeNull().ToString().ShouldBe($"Bearer {TestProviders.Key}");
        request.Body.ShouldBeJson("""
            {
              "model": "small-model",
              "input": [
                {"type":"message","role":"system","content":"Be brief."},
                {"type":"message","role":"user","content":"What does the file say?"},
                {"type":"message","role":"assistant","content":"I will look."},
                {"type":"function_call","call_id":"call_1","name":"read_file","arguments":"{\"path\":\"README.md\",\"lines\":20}"},
                {"type":"function_call_output","call_id":"call_1","output":"# Title"}
              ],
              "store": false,
              "truncation": "disabled",
              "include": ["reasoning.encrypted_content"],
              "instructions": "You read files.",
              "max_output_tokens": 500,
              "temperature": 0.5,
              "tools": [{"type":"function","name":"read_file","description":"Reads a file.","parameters":{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]},"strict":false}]
            }
            """);
    }

    /// <summary>The options that choose a tool and an effort use the names of the specification.</summary>
    [Fact]
    public async Task A_request_can_demand_one_tool_and_an_effort()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var options = Conversations.WithTool;
        options.ToolMode = ChatToolMode.RequireSpecific("read_file");
        options.AllowMultipleToolCalls = false;
        options.Reasoning = new ReasoningOptions { Effort = ReasoningEffort.ExtraHigh };

        // Act
        await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("tool_choice").ShouldBeJson("""{"type":"function","name":"read_file"}""");
        handler.LastRequest.Property("parallel_tool_calls").ShouldBe("false");
        handler.LastRequest.Property("reasoning").ShouldBeJson("""{"effort":"xhigh"}""");
    }

    /// <summary>Text, usage and identity are read.</summary>
    [Fact]
    public async Task An_answer_with_text_is_read()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        answer.ResponseId.ShouldBe("resp_1");
        answer.ModelId.ShouldBe("small-model-2026");
        answer.CreatedAt.ShouldBe(DateTimeOffset.FromUnixTimeSeconds(1797674400));
        answer.FinishReason.ShouldBe(ChatFinishReason.Stop);
        var usage = answer.Usage.ShouldNotBeNull();
        usage.InputTokenCount.ShouldBe(60);
        usage.OutputTokenCount.ShouldBe(18);
        usage.TotalTokenCount.ShouldBe(78);
        usage.CachedInputTokenCount.ShouldBe(5);
        usage.ReasoningTokenCount.ShouldBe(7);
    }

    /// <summary>Reasoning and tool calls are read, and items of an unknown type are skipped.</summary>
    [Fact]
    public async Task An_answer_with_a_tool_call_is_read()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesToolCall);

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.ToolCalls);
        var contents = answer.Messages.ShouldHaveSingleItem().Contents;
        contents.ShouldHaveCount(2);
        contents[0].ShouldBeOfType<TextReasoningContent>().Text.ShouldBe("Look at the file.");
        var call = contents[1].ShouldBeOfType<FunctionCallContent>();
        call.CallId.ShouldBe("call_1");
        call.Name.ShouldBe("read_file");
        call.Arguments.ShouldNotBeNull()["path"].ShouldBeOfType<JsonElement>().GetString().ShouldBe("README.md");
    }

    /// <summary>Models that reason need their sealed reasoning back, and only the model that sealed it can open it.</summary>
    [Theory]
    [InlineData("small-model", true)]
    [InlineData("other-model", false)]
    public async Task Sealed_reasoning_goes_back_only_to_the_model_that_wrote_it(string nextModel, bool isSent)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesToolCall);
        var provider = TestProviders.Custom(handler);
        var first = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        await provider.Ask(TestProviders.Model with { Id = nextModel }, TestProviders.Anything, first.Messages, null, TestContext.Current.CancellationToken);

        // Assert
        var input = handler.LastRequest.Property("input").ShouldNotBeNull();
        input.Contains("""{"type":"reasoning","id":"rs_1","summary":[{"type":"summary_text","text":"Look at the file."}],"encrypted_content":"c2VhbGVk"}""", StringComparison.Ordinal).ShouldBe(isSent);
        input.ShouldContain("function_call", StringComparison.Ordinal);
    }

    /// <summary>The sealed reasoning still goes back after the conversation was stored.</summary>
    [Fact]
    public async Task Sealed_reasoning_survives_storage()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesToolCall);
        var provider = TestProviders.Custom(handler);
        var first = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);
        var type = AIJsonUtilities.DefaultOptions.GetTypeInfo<IList<ChatMessage>>();

        var stored = JsonSerializer.Serialize(first.Messages, type);

        // Act
        await provider.Ask(
            TestProviders.Model, TestProviders.Anything, JsonSerializer.Deserialize(stored, type).ShouldNotBeNull(), null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("input").ShouldNotBeNull().ShouldContain("\"id\":\"rs_1\"", StringComparison.Ordinal);
    }

    /// <summary>An answer that is not finished is not an empty answer.</summary>
    [Theory]
    [InlineData("queued")]
    [InlineData("in_progress")]
    [InlineData("cancelled")]
    public async Task An_answer_that_is_not_finished_is_a_failure(string status)
    {
        // Act
        var exception = await TestProviders.Failure(TestProviders.Settings(ModelProviderKind.Custom), _ => HttpResponseFactory.Json($$"""{"status":"{{status}}","output":[]}"""));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
    }

    /// <summary>An incomplete answer without a reason was cut off.</summary>
    [Fact]
    public async Task An_incomplete_answer_without_a_reason_was_cut_off()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"incomplete","output":[]}""");

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.Length);
    }

    /// <summary>An answer that stopped early says why.</summary>
    [Theory]
    [InlineData("max_output_tokens", "length")]
    [InlineData("content_filter", "content_filter")]
    public async Task An_incomplete_answer_says_why(string reason, string expected)
    {
        // Arrange
        using var handler = TestProviders.Answer($$"""{"status":"incomplete","incomplete_details":{"reason":"{{reason}}"},"output":[]}""");

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldNotBeNull().Value.ShouldBe(expected);
    }

    /// <summary>A refusal is not mistaken for an answer.</summary>
    [Fact]
    public async Task A_refusal_is_an_error_in_the_answer()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[{"type":"refusal","refusal":"I cannot do that."}]}]}""");

        // Act
        var answer = await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.ContentFilter);
        answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<ErrorContent>().Message.ShouldBe("I cannot do that.");
    }

    /// <summary>A failure can arrive with a successful status.</summary>
    [Fact]
    public async Task A_failed_answer_is_a_failure()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"status":"failed","error":{"code":"server_error","message":"secret details"},"output":[]}""");

        var act = async () => await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<ModelRequestException>();

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
        exception.Code.ShouldBe("server_error");
        exception.Message.ShouldNotContain("secret details", StringComparison.Ordinal);
    }

    /// <summary>The caller can forbid tools or demand any of them.</summary>
    [Theory]
    [InlineData(false, "none")]
    [InlineData(true, "required")]
    public async Task A_request_can_forbid_or_demand_tools(bool isDemanded, string expected)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ResponsesText);
        var options = Conversations.WithTool;
        options.ToolMode = isDemanded ? ChatToolMode.RequireAny : ChatToolMode.None;

        // Act
        await TestProviders.Custom(handler).Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("tool_choice").ShouldBeJson($"\"{expected}\"");
    }

    /// <summary>Open models write their reasoning as content, others only a summary or nothing that can be read.</summary>
    [Theory]
    [InlineData("""{"summary":[],"content":[{"type":"reasoning_text","text":"Think."}]}""", "Think.", """[{"type":"summary_text","text":"Think."}]""")]
    [InlineData("""{"summary":[]}""", "", "[]")]
    public async Task Reasoning_is_read_and_sent_back_in_every_shape(string parts, string expected, string summary)
    {
        // Arrange
        using var handler = TestProviders.Answer(
            $$"""{"status":"completed","error":null,"output":[{"type":"reasoning","id":"rs_1","encrypted_content":"c2VhbGVk",{{parts.AsSpan(1)}}]}""");
        var provider = TestProviders.Custom(handler);

        var answer = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        await provider.Ask(TestProviders.Model, TestProviders.Anything, answer.Messages, null, TestContext.Current.CancellationToken);

        // Assert
        answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<TextReasoningContent>().Text.ShouldBe(expected);
        handler.LastRequest.Property("input").ShouldBeJson($$"""[{"type":"reasoning","id":"rs_1","summary":{{summary}},"encrypted_content":"c2VhbGVk"}]""");
    }

    /// <summary>An error in an answer counts whatever the status says.</summary>
    [Fact]
    public async Task An_error_counts_also_in_a_completed_answer()
    {
        // Act
        var exception = await TestProviders.Failure(
            TestProviders.Settings(ModelProviderKind.Custom), _ => HttpResponseFactory.Json("""{"status":"completed","error":{"code":"x"},"output":[]}"""));

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
    }
}
