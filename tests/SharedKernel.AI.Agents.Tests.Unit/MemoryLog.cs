namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Keeps the steps of a session in memory.</summary>
internal sealed class MemoryLog : IAgentLog
{
    /// <summary>Gets the steps.</summary>
    internal List<AgentEvent> Entries { get; } = [];

    /// <summary>Gets the kinds of the steps.</summary>
    internal IEnumerable<AgentEventKind> Kinds => Entries.Select(static entry => entry.Kind);

    /// <summary>Returns the steps of a kind.</summary>
    internal IReadOnlyList<AgentEvent> Of(AgentEventKind kind) => [.. Entries.Where(entry => entry.Kind == kind)];

    /// <summary>Gets or sets what happens before a step is kept.</summary>
    internal Action<AgentEvent> Before { get; set; } = static _ => { };

    /// <inheritdoc />
    public Task Append(AgentEvent entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Before(entry);
        Entries.Add(entry);
        return Task.CompletedTask;
    }
}
