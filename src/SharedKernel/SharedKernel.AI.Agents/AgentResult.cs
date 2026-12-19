namespace SharedKernel.AI.Agents;

/// <summary>How a session ended.</summary>
/// <param name="Outcome">Why it ended.</param>
/// <param name="Answer">The final answer, or an empty text when there is none.</param>
/// <param name="Rounds">How many times the model was asked.</param>
/// <param name="InputTokens">How many tokens the models read, as far as they said.</param>
/// <param name="OutputTokens">How many tokens the models wrote, as far as they said.</param>
public sealed record AgentResult(AgentOutcome Outcome, string Answer, int Rounds, long InputTokens, long OutputTokens);
