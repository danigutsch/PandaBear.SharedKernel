using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks that traces show what an agent did, but never what it read or wrote.</summary>
public sealed class AgentTelemetryTests
{
    [Theory]
    [InlineData("tool")]
    [InlineData("model")]
    [InlineData("log")]
    public async Task Traces_have_names_and_token_counts_but_no_content(string broken)
    {
        // Arrange
        var name = $"plan-{Guid.NewGuid():N}";
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == AgentTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var session = new TestSession { Echo = static _ => throw new InvalidOperationException("PRIVATE-failure") };
        session.Assignment = session.Assignment with { Name = name, Instructions = "PRIVATE-instructions", Prompt = "PRIVATE-prompt" };
        if (broken == "model")
        {
            session.Model.Does(static _ => throw new InvalidOperationException("PRIVATE-failure"));
        }

        session.Log.Before = entry =>
        {
            if (broken == "log" && entry.Kind is AgentEventKind.ToolCall)
            {
                throw new InvalidOperationException("PRIVATE-failure");
            }
        };
        session.Model.Answers(new TextContent("PRIVATE-answer"), TestSession.Call("1", "PRIVATE-argument"));
        Func<Task> run = async () => await session.Run();

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("PRIVATE-failure");
        var root = spans.Where(span => span.DisplayName.Contains(name, StringComparison.Ordinal)).ToArray().ShouldHaveSingleItem();
        var own = spans.Where(span => span.TraceId == root.TraceId).ToArray();
        own.Any(static span => span.DisplayName == "execute_tool echo").ShouldBe(broken == "tool");
        var texts = own.SelectMany(static span => span.TagObjects.Select(static tag => $"{tag.Key}={tag.Value}").Append(span.StatusDescription).Concat(span.Events.SelectMany(static e => e.Tags.Select(static tag => $"{tag.Value}")))).ToArray();
        own.Count(static span => span.DisplayName.StartsWith("chat", StringComparison.Ordinal)).ShouldBe(1);
        texts.Contains("gen_ai.usage.input_tokens=100").ShouldBe(broken != "model");
        string.Join('\n', texts).ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }
}
