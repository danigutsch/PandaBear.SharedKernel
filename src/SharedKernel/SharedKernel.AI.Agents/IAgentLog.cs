namespace SharedKernel.AI.Agents;

/// <summary>Keeps the steps of a session as they happen.</summary>
public interface IAgentLog
{
    /// <summary>Adds a step. The session goes on only after this completes, and fails when it fails.</summary>
    /// <param name="entry">The step.</param>
    /// <param name="cancellationToken">Cancels the write. The last step of a canceled session is written without it.</param>
    /// <returns>A task that completes when the step is kept.</returns>
    Task Append(AgentEvent entry, CancellationToken cancellationToken);
}
