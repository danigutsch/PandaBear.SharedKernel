using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A model that gives prepared answers, and keeps what it was asked.</summary>
internal sealed class ScriptedModel : IChatClient
{
    private readonly Queue<Func<CancellationToken, Task<ChatResponse>>> _answers = new();

    /// <summary>Gets the messages of every request.</summary>
    internal List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    /// <summary>Gets the options of every request.</summary>
    internal List<ChatOptions?> Options { get; } = [];

    /// <summary>Returns what the tools answered to the last request.</summary>
    internal IReadOnlyList<string?> LastResults => [.. Requests[^1][^1].Contents.OfType<FunctionResultContent>().Select(static result => result.Result?.ToString())];

    /// <summary>Adds an answer with 100 read and 10 written tokens.</summary>
    internal ScriptedModel Answers(params AIContent[] contents) => Answers(ChatFinishReason.Stop, contents);

    /// <summary>Adds an answer that ended for a reason.</summary>
    internal ScriptedModel Answers(ChatFinishReason reason, params AIContent[] contents) => Does(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, contents))
    {
        ModelId = "scripted-1",
        FinishReason = reason,
        Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10 },
    }));

    /// <summary>Adds an answer that is computed, or fails.</summary>
    internal ScriptedModel Does(Func<CancellationToken, Task<ChatResponse>> answer)
    {
        _answers.Enqueue(answer);
        return this;
    }

    /// <summary>Creates a tool call.</summary>
    internal static FunctionCallContent Call(string id, string tool, Dictionary<string, object?>? arguments = null) => new(id, tool, arguments ?? []);

    /// <inheritdoc />
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        Requests.Add([.. messages]);
        Options.Add(options);
        return await _answers.Dequeue()(cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
