namespace SharedKernel.AI.Agents;

/// <summary>Ends a session from inside of the loop of the agent. Its message is safe for traces.</summary>
internal sealed class AgentStopException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="AgentStopException"/> class.</summary>
    public AgentStopException()
        : this("The session ends here.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AgentStopException"/> class with a message.</summary>
    /// <param name="message">The message.</param>
    public AgentStopException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AgentStopException"/> class with a message and a cause.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public AgentStopException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Gets the limit that was reached, or <see langword="null"/> when something broke.</summary>
    internal AgentOutcome? Outcome { get; init; }
}
