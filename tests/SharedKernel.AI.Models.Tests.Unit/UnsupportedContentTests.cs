namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Checks that nothing is dropped from a request without notice.</summary>
public sealed class UnsupportedContentTests
{
    /// <summary>An option that the format cannot carry is refused.</summary>
    [Theory]
    [InlineData(ModelFormat.OpenResponses)]
    [InlineData(ModelFormat.ChatCompletions)]
    public async Task An_option_that_cannot_be_sent_is_refused(ModelFormat format)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);
        ChatOptions[] refused =
        [
            new() { ConversationId = "1" }, new() { StopSequences = ["x"] }, new() { TopK = 1 }, new() { Seed = 1 }, new() { ResponseFormat = ChatResponseFormat.Json },
            new() { Tools = [new HostedWebSearchTool()] }, new() { ModelId = "other" }, new() { AdditionalProperties = new() { ["x"] = 1 } },
            new() { RawRepresentationFactory = _ => null }, new() { Reasoning = new() { Output = ReasoningOutput.Summary } },
            new() { AllowBackgroundResponses = true },
        ];

        // Act, Assert
        foreach (var options in refused)
        {
            var act = async () => await TestProviders.Custom(handler, format).Ask(
                TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);
            await act.ShouldThrow<NotSupportedException>();
        }

        handler.Requests.ShouldBeEmpty();
    }

    /// <summary>Content that the format cannot carry is refused.</summary>
    [Theory]
    [InlineData(ModelFormat.OpenResponses)]
    [InlineData(ModelFormat.ChatCompletions)]
    public async Task Content_that_cannot_be_sent_is_refused(ModelFormat format)
    {
        // Arrange
        using var handler = TestProviders.Answer(RecordedAnswers.ChatText);
        var image = new ChatMessage(ChatRole.User, [new DataContent(new byte[] { 1 }, "image/png")]);

        // Act
        var act = async () => await TestProviders.Custom(handler, format).Ask(TestProviders.Model, TestProviders.Anything, [image], null, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.ShouldThrow<NotSupportedException>();
        exception.Message.ShouldBe("'DataContent' cannot be sent to the model.");
        handler.Requests.ShouldBeEmpty();
    }

    /// <summary>An option without a value asks for nothing, so there is nothing to refuse.</summary>
    [Theory]
    [InlineData(ModelFormat.OpenResponses, RecordedAnswers.ResponsesText)]
    [InlineData(ModelFormat.ChatCompletions, RecordedAnswers.ChatText)]
    public async Task An_empty_option_is_not_refused(ModelFormat format, string body)
    {
        // Arrange
        using var handler = TestProviders.Answer(body);
        var options = new ChatOptions { StopSequences = [], AdditionalProperties = [], AllowBackgroundResponses = false };

        // Act
        var answer = await TestProviders.Custom(handler, format).Ask(
            TestProviders.Model, TestProviders.Anything, [new(ChatRole.User, "Hi")], options, TestContext.Current.CancellationToken);

        // Assert
        answer.Text.ShouldBe("Hello");
    }
}
