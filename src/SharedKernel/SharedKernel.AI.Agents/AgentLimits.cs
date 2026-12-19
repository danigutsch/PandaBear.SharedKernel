namespace SharedKernel.AI.Agents;

/// <summary>When a session ends although the agent is not done.</summary>
public sealed record AgentLimits
{
    /// <summary>Gets how many times the model is asked. The default is 100.</summary>
    public int Rounds { get; init; } = 100;

    /// <summary>Gets how many tokens all rounds may read and write together, checked before each round. The default is 2,000,000. Models that do not report tokens are not limited by it.</summary>
    public long Tokens { get; init; } = 2_000_000;

    /// <summary>Gets how long the session takes at most. The default is one hour.</summary>
    public TimeSpan Time { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Gets how many tool calls in a row may be refused or fail. The default is 10.</summary>
    public int FailedCalls { get; init; } = 10;
}
