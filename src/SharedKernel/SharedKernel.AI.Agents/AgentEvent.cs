namespace SharedKernel.AI.Agents;

/// <summary>One step of a session. Secrets that were recognized are removed from it, and long text is shortened.</summary>
/// <param name="Number">The position in the session, from 1.</param>
/// <param name="Time">When it happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Text">The content.</param>
public sealed record AgentEvent(int Number, DateTimeOffset Time, AgentEventKind Kind, string Text)
{
    /// <summary>Gets the name of the tool, for a call and its result.</summary>
    public string? Tool { get; init; }

    /// <summary>Gets the identifier that a tool call shares with its result.</summary>
    public string? CallId { get; init; }

    /// <summary>Gets the model that answered.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the number of tokens that the model read, or <see langword="null"/> when it did not say.</summary>
    public long? InputTokens { get; init; }

    /// <summary>Gets the number of tokens that the model wrote, or <see langword="null"/> when it did not say.</summary>
    public long? OutputTokens { get; init; }

    /// <summary>Gets how long the model or the tool took.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets a value indicating whether the tool refused or failed.</summary>
    public bool IsError { get; init; }
}
