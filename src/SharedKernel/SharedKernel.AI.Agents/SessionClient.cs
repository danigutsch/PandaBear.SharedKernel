using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents;

/// <summary>Stands between the loop of the agent and the model: it applies the limits and keeps every answer before the loop acts on it.</summary>
internal sealed class SessionClient(IChatClient model, SessionProgress progress) : DelegatingChatClient(model)
{
    private readonly List<string> _answered = [];

    /// <inheritdoc />
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<ChatMessage> all = [.. messages];
        await AddMissingResults(all, cancellationToken).ConfigureAwait(false);
        progress.StartRound();
        var start = progress.Clock.GetTimestamp();
        var response = await base.GetResponseAsync(all, options, cancellationToken).ConfigureAwait(false);
        await progress.AddAnswer(response, progress.Clock.GetElapsedTime(start), cancellationToken).ConfigureAwait(false);
        return response;
    }

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Always, because such an answer would not be kept.</exception>
    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A session needs whole answers.");

    /// <summary>Runs a tool for the loop. Mistakes of the model are explained to it, and anything else ends the session.</summary>
    /// <exception cref="AgentStopException">The session ends.</exception>
    public async ValueTask<object?> Invoke(FunctionInvocationContext context, CancellationToken ct)
    {
        var start = progress.Clock.GetTimestamp();
        var (text, isError) = await progress.Guard(async () => await Answer(context, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        _answered.Add(context.CallContent.CallId);
        await progress.AddResult(
            new AgentEvent(0, default, AgentEventKind.ToolResult, text)
            {
                Tool = context.Function.Name,
                CallId = context.CallContent.CallId,
                Duration = progress.Clock.GetElapsedTime(start),
                IsError = isError,
            },
            ct).ConfigureAwait(false);
        return text;
    }

    private static async Task<(string Text, bool IsError)> Answer(FunctionInvocationContext context, CancellationToken ct)
    {
        if (context.CallContent.Exception is not null)
        {
            return ("Error: The arguments are not valid JSON.", true);
        }

        try
        {
            return (SessionText.Of(await context.Function.InvokeAsync(context.Arguments, ct).ConfigureAwait(false)), false);
        }
        catch (Exception exception) when (exception is AgentToolException or ArgumentException or JsonException)
        {
            return ($"Error: {exception.Message}", true);
        }
    }

    // The loop answers a call of an unknown tool itself.
    private async Task AddMissingResults(IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        var results = messages.Reverse().TakeWhile(static message => message.Role == ChatRole.Tool).Reverse().SelectMany(static message => message.Contents).OfType<FunctionResultContent>();
        foreach (var result in results.Where(result => !_answered.Remove(result.CallId)))
        {
            var call = messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>().LastOrDefault(call => call.CallId == result.CallId);
            await progress.AddResult(new AgentEvent(0, default, AgentEventKind.ToolResult, SessionText.Of(result.Result)) { Tool = call?.Name, CallId = result.CallId, IsError = true }, ct).ConfigureAwait(false);
        }

        // WHY: some providers use the same identifiers again in the next round.
        _answered.Clear();
    }
}
