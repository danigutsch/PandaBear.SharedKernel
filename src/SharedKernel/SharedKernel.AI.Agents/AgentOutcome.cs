namespace SharedKernel.AI.Agents;

/// <summary>Why a session ended.</summary>
public enum AgentOutcome
{
    /// <summary>The agent gave its final answer. It says nothing about whether the answer is right.</summary>
    Completed,

    /// <summary>The model was asked as often as allowed.</summary>
    RoundLimit,

    /// <summary>The tokens were used up.</summary>
    TokenLimit,

    /// <summary>The time was used up.</summary>
    TimeLimit,

    /// <summary>Too many tool calls in a row were refused or failed.</summary>
    RepeatedErrors,

    /// <summary>The final answer was cut off, because it was too long for the model.</summary>
    CutOff,

    /// <summary>The model or its provider refused to answer.</summary>
    Refused,
}
