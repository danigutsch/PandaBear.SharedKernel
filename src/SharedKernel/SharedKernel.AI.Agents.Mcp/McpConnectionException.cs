namespace SharedKernel.AI.Agents.Mcp;

/// <summary>A Model Context Protocol server did not start or did not answer. The message has no text of the server.</summary>
public sealed class McpConnectionException : Exception
{
    /// <summary>Creates the exception.</summary>
    public McpConnectionException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong.</param>
    public McpConnectionException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The cause.</param>
    public McpConnectionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
