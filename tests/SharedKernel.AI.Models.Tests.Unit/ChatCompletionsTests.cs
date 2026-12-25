using System.Text.Json;

namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks requests and answers in the chat completions format.</summary>
public sealed class ChatCompletionsTests
{
    /// <summary>Text and calls of one turn travel in one message, and instructions come first.</summary>
    [Fact]
    public async Task A_request_holds_the_conversation_and_the_tools()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);

        // Act
        await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, Conversations.WithToolResult, Conversations.WithTool, TestContext.Current.CancellationToken);

        // Assert
        var request = handler.LastRequest.ShouldNotBeNull();
        request.Message.RequestUri.ShouldBe(new Uri("https://models.example/v1/chat/completions"));
        request.Body.ShouldBeJson("""
            {
              "model": "small-model",
              "messages": [
                {"role":"system","content":"You read files."},
                {"role":"system","content":"Be brief."},
                {"role":"user","content":"What does the file say?"},
                {"role":"assistant","content":"I will look.","tool_calls":[{"id":"call_1","type":"function","function":{"name":"read_file","arguments":"{\"path\":\"README.md\",\"lines\":20}"}}]},
                {"role":"tool","tool_call_id":"call_1","content":"# Title"}
              ],
              "max_tokens": 500,
              "temperature": 0.5,
              "tools": [{"type":"function","function":{"name":"read_file","description":"Reads a file.","parameters":{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]}}}]
            }
            """);
    }

    /// <summary>The options that choose a tool and an effort use the names of the format.</summary>
    [Theory]
    [InlineData("none", "\"none\"")]
    [InlineData("any", "\"required\"")]
    [InlineData("one", """{"type":"function","function":{"name":"read_file"}}""")]
    public async Task A_request_can_choose_tools_and_an_effort(string mode, string expected)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);
        var options = Conversations.WithTool;
        options.ToolMode = mode switch { "none" => ChatToolMode.None, "any" => ChatToolMode.RequireAny, _ => ChatToolMode.RequireSpecific("read_file") };
        options.Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low };

        // Act
        await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("tool_choice").ShouldBeJson(expected);
        handler.LastRequest.Property("reasoning_effort").ShouldBe("\"low\"");
    }

    /// <summary>Text, usage and identity are read.</summary>
    [Fact]
    public async Task An_answer_with_text_is_read()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        answer.ResponseId.ShouldBe("chat_1");
        answer.ModelId.ShouldBe("small-model-2026");
        answer.CreatedAt.ShouldBe(DateTimeOffset.FromUnixTimeSeconds(1797674400));
        answer.FinishReason.ShouldBe(ChatFinishReason.Stop);
        var usage = answer.Usage.ShouldNotBeNull();
        usage.InputTokenCount.ShouldBe(60);
        usage.OutputTokenCount.ShouldBe(18);
        usage.CachedInputTokenCount.ShouldBe(5);
        usage.ReasoningTokenCount.ShouldBe(7);
    }

    /// <summary>Reasoning and tool calls are read.</summary>
    [Fact]
    public async Task An_answer_with_a_tool_call_is_read()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatToolCall);

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.ToolCalls);
        answer.Usage.ShouldBeNull("An answer without token counts must not look like one that used none.");
        var contents = answer.Messages.ShouldHaveSingleItem().Contents;
        contents.ShouldHaveCount(2);
        contents[0].ShouldBeOfType<TextReasoningContent>().Text.ShouldBe("Look at the file.");
        contents[1].ShouldBeOfType<FunctionCallContent>().Arguments.ShouldNotBeNull()["path"].ShouldBeOfType<JsonElement>().GetString().ShouldBe("README.md");
    }

    /// <summary>Small models write broken arguments now and then. The caller can tell the model, and the next request stays valid.</summary>
    [Fact]
    public async Task Broken_arguments_are_kept_as_an_error_of_the_call()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"choices":[{"finish_reason":"tool_calls","message":{"tool_calls":[{"id":"call_1","function":{"name":"read_file","arguments":"{\"path\":"}}]}}]}""");
        var provider = TestProviders.Custom(handler, ModelFormat.ChatCompletions);

        // Act
        var answer = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);
        await provider.Ask(TestProviders.Model, TestProviders.Anything, answer.Messages, null, TestContext.Current.CancellationToken);

        // Assert
        var call = answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<FunctionCallContent>();
        call.Exception.ShouldNotBeNull();
        handler.LastRequest.Property("messages").ShouldBeJson("""[{"role":"assistant","content":null,"tool_calls":[{"id":"call_1","type":"function","function":{"name":"read_file","arguments":"{}"}}]}]""");
    }

    /// <summary>Some servers write the arguments as an object. Anything else than text or an object is broken.</summary>
    [Theory]
    [InlineData("""{"path":"README.md"}""", true)]
    [InlineData("[1]", false)]
    [InlineData("5", false)]
    public async Task Arguments_can_be_an_object(string arguments, bool isRead)
    {
        // Arrange
        using var handler = TestProviders.Answer($$$"""{"choices":[{"message":{"tool_calls":[{"id":"call_1","function":{"name":"read_file","arguments":{{{arguments}}}}}]}}]}""");

        // Act
        var act = async () => await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        if (isRead)
        {
            var response = await act();
            var call = response.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<FunctionCallContent>();
            call.Arguments.ShouldNotBeNull()["path"].ShouldBeOfType<JsonElement>().GetString().ShouldBe("README.md");
        }
        else
        {
            var exception = await act.ShouldThrow<ModelRequestException>();
            exception.Problem.ShouldBe(ModelProblem.InvalidAnswer);
        }
    }

    /// <summary>A call without arguments is a call of a tool that needs none.</summary>
    [Theory]
    [InlineData("""{"name":"list_files"}""")]
    [InlineData("""{"name":"list_files","arguments":null}""")]
    [InlineData("""{"name":"list_files","arguments":""}""")]
    public async Task Arguments_can_be_missing(string function)
    {
        // Arrange
        using var handler = TestProviders.Answer($$$"""{"choices":[{"message":{"tool_calls":[{"id":"call_1","function":{{{function}}}}]}}]}""");

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        var call = answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<FunctionCallContent>();
        call.Exception.ShouldBeNull();
        call.Arguments.ShouldNotBeNull().Count.ShouldBe(0);
    }

    /// <summary>A conversation must not break for good because a model wrote half a character.</summary>
    [Fact]
    public async Task Arguments_with_half_a_character_are_broken_arguments()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"choices":[{"message":{"tool_calls":[{"id":"call_1","function":{"name":"read_file","arguments":"{\"path\":\"\\ud83d\"}"}}]}}]}""");
        var provider = TestProviders.Custom(handler, ModelFormat.ChatCompletions);

        var answer = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        await provider.Ask(TestProviders.Model, TestProviders.Anything, answer.Messages, null, TestContext.Current.CancellationToken);

        // Assert
        answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<FunctionCallContent>().Exception.ShouldNotBeNull();
        handler.Requests.ShouldHaveCount(2);
    }

    /// <summary>Some servers count in milliseconds. The time of an answer is not worth a failure.</summary>
    [Theory]
    [InlineData(ModelFormat.ChatCompletions, """{"created":1766139840000000,"choices":[{"message":{"content":"Hello"}}]}""")]
    [InlineData(ModelFormat.OpenResponses, """{"created_at":-99999999999999,"output":[{"type":"message","content":[{"type":"output_text","text":"Hello"}]}]}""")]
    public async Task An_impossible_time_is_left_out(ModelFormat format, string body)
    {
        // Arrange
        using var handler = TestProviders.Answer(body);

        // Act
        var answer = await TestProviders.Custom(handler, format).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
        answer.CreatedAt.ShouldBeNull();
    }

    /// <summary>The reasons for an early end are told apart. Z.ai reports an overloaded server this way.</summary>
    [Theory]
    [InlineData("length", "length")]
    [InlineData("model_context_window_exceeded", "length")]
    [InlineData("content_filter", "content_filter")]
    [InlineData("sensitive", "content_filter")]
    public async Task An_answer_that_ended_early_says_why(string reason, string expected)
    {
        // Arrange
        using var handler = TestProviders.Answer($$$"""{"choices":[{"finish_reason":"{{{reason}}}","message":{"content":"Hel"}}]}""");

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldNotBeNull().Value.ShouldBe(expected);
    }

    /// <summary>A failure can arrive with a successful status.</summary>
    [Theory]
    [InlineData("""{"error":{"code":502,"message":"secret details"}}""")]
    [InlineData("""{"choices":[{"finish_reason":"error","message":{"content":""}}]}""")]
    [InlineData("""{"choices":[{"finish_reason":"network_error","message":{"content":""}}]}""")]
    public async Task A_failed_answer_is_a_failure(string body)
    {
        // Arrange
        using var handler = TestProviders.Answer(body);

        var act = async () => await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        var exception = await act.ShouldThrow<ModelRequestException>();

        // Assert
        exception.Problem.ShouldBe(ModelProblem.Unavailable);
        exception.Message.ShouldNotContain("secret details", StringComparison.Ordinal);
    }

    /// <summary>Every effort and the other limits use the names of the format.</summary>
    [Theory]
    [InlineData(ReasoningEffort.None, "none")]
    [InlineData(ReasoningEffort.Medium, "medium")]
    [InlineData(ReasoningEffort.High, "high")]
    public async Task Every_effort_has_a_name(ReasoningEffort effort, string expected)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);
        var options = new ChatOptions { TopP = 0.5f, Reasoning = new ReasoningOptions { Effort = effort } };

        // Act
        await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("reasoning_effort").ShouldBeJson($"\"{expected}\"");
        handler.LastRequest.Property("top_p").ShouldBeJson("0.5");
    }

    /// <summary>Providers use two names for the reasoning. Some send both with the same text.</summary>
    [Theory]
    [InlineData("""{"content":"Hello","reasoning":"Think."}""")]
    [InlineData("""{"content":"Hello","reasoning_content":"Think."}""")]
    [InlineData("""{"content":"Hello","reasoning_content":"Think.","reasoning":"Other."}""")]
    public async Task Reasoning_is_read_under_both_names(string message)
    {
        // Arrange
        using var handler = TestProviders.Answer($$"""{"choices":[{"finish_reason":"stop","message":{{message}}}]}""");

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.Messages.ShouldHaveSingleItem().Contents[0].ShouldBeOfType<TextReasoningContent>().Text.ShouldBe("Think.");
        answer.Text.ShouldBe("Hello");
    }

    /// <summary>Some servers send an empty refusal with every answer.</summary>
    [Fact]
    public async Task An_empty_refusal_is_no_refusal()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"choices":[{"finish_reason":"stop","message":{"content":"Hello","refusal":""}}]}""");

        // Act
        var answer = await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.Stop);
        answer.Text.ShouldBe("Hello");
    }

    /// <summary>A tool that returns nothing still answers its call.</summary>
    [Fact]
    public async Task A_tool_result_without_a_value_is_sent_as_empty_text()
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);
        ChatMessage[] messages = [new(ChatRole.Tool, [new FunctionResultContent("call_1", null)])];

        // Act
        await TestProviders.Custom(handler, ModelFormat.ChatCompletions).Ask(
            TestProviders.Model, TestProviders.Anything, messages, null, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest.Property("messages").ShouldBeJson("""[{"role":"tool","tool_call_id":"call_1","content":""}]""");
    }

    /// <summary>A refusal is not mistaken for an answer, and the model sees it in the next request.</summary>
    [Fact]
    public async Task A_refusal_is_an_error_in_the_answer()
    {
        // Arrange
        using var handler = TestProviders.Answer("""{"choices":[{"finish_reason":"stop","message":{"content":null,"refusal":"I cannot do that."}}]}""");
        var provider = TestProviders.Custom(handler, ModelFormat.ChatCompletions);

        var answer = await provider.Ask(TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], null, TestContext.Current.CancellationToken);

        // Act
        await provider.Ask(TestProviders.Model, TestProviders.Anything, answer.Messages, null, TestContext.Current.CancellationToken);

        // Assert
        answer.FinishReason.ShouldBe(ChatFinishReason.ContentFilter);
        answer.Messages.ShouldHaveSingleItem().Contents.ShouldHaveSingleItem().ShouldBeOfType<ErrorContent>().Message.ShouldBe("I cannot do that.");
        handler.LastRequest.Property("messages").ShouldBeJson("""[{"role":"assistant","content":"I cannot do that."}]""");
    }
}
