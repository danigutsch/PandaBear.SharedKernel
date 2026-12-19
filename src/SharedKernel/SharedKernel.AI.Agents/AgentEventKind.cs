namespace SharedKernel.AI.Agents;

/// <summary>What happened in a session.</summary>
public enum AgentEventKind
{
    /// <summary>The instructions of the agent.</summary>
    Instructions,

    /// <summary>The task it was given.</summary>
    Prompt,

    /// <summary>A model answered. The event has the model, its tokens and the duration.</summary>
    ModelCall,

    /// <summary>The model explained how it thinks.</summary>
    Reasoning,

    /// <summary>The model wrote text.</summary>
    Answer,

    /// <summary>The model asked for a tool. The text holds the arguments as JSON.</summary>
    ToolCall,

    /// <summary>A tool answered.</summary>
    ToolResult,

    /// <summary>Something failed, and the session cannot go on.</summary>
    Error,

    /// <summary>The session ended. The text is the <see cref="AgentOutcome"/>, or <c>Canceled</c> or <c>Failed</c>.</summary>
    End,
}
