namespace SharedKernel.AI.Agents;

/// <summary>A tool refused a call, and the model should read why. An <see cref="ArgumentException"/> and a
/// <see cref="System.Text.Json.JsonException"/> are explained to the model too, because wrong arguments cause them. Any other exception of a tool
/// ends the session.</summary>
public sealed class AgentToolException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class.</summary>
    public AgentToolException()
        : this("The tool refused the call.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class with a message.</summary>
    /// <param name="message">What was wrong and what to do instead, written for the model.</param>
    public AgentToolException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AgentToolException"/> class with a message and a cause.</summary>
    /// <param name="message">What was wrong and what to do instead, written for the model.</param>
    /// <param name="innerException">The cause, which the model does not see.</param>
    public AgentToolException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
