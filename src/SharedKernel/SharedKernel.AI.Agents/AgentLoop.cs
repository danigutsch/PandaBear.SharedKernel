using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents;

/// <summary>Puts Agent Framework, the traces and the session together. Nothing else in this package knows how they fit.</summary>
internal static class AgentLoop
{
    /// <summary>Runs the loop until the agent is done.</summary>
    /// <param name="client">The model.</param>
    /// <param name="assignment">What to do.</param>
    /// <param name="progress">The session.</param>
    /// <param name="ct">Cancels the loop.</param>
    /// <returns>How the last answer ended, and its text.</returns>
    /// <exception cref="AgentStopException">A limit was reached, or something broke.</exception>
    /// <exception cref="InvalidOperationException">The model answered with an error.</exception>
    public static async Task<(AgentOutcome Outcome, string Answer)> Run(IChatClient client, AgentAssignment assignment, SessionProgress progress, CancellationToken ct)
    {
        using var borrowed = new BorrowedClient(client, progress);
        using var traced = new OpenTelemetryChatClient(borrowed, sourceName: AgentTelemetry.SourceName) { EnableSensitiveData = false };
        using var session = new SessionClient(traced, progress);

        // WHY: The session client ends the loop, because this one would end it without saying so.
        using var loop = new FunctionInvokingChatClient(session, functionInvocationServices: new NoServices())
        {
            MaximumIterationsPerRequest = int.MaxValue,
            MaximumConsecutiveErrorsPerRequest = 0,
            FunctionInvoker = session.Invoke,
        };
        using var skills = SkillTools.Create(assignment.Skills);
        var agent = new ChatClientAgent(loop, new ChatClientAgentOptions
        {
            Name = assignment.Name,
            UseProvidedChatClientAsIs = true,
            AIContextProviders = skills is null ? [] : [skills],
            ChatOptions = new ChatOptions { Instructions = assignment.Instructions, Tools = [.. assignment.Tools] },
        });
        using var tracedAgent = new OpenTelemetryAgent(agent, AgentTelemetry.SourceName) { EnableSensitiveData = false };
        var response = await tracedAgent.RunAsync(assignment.Prompt, cancellationToken: ct).ConfigureAwait(false);
        var last = response.Messages.Count > 0 ? response.Messages[^1] : null;
        return (Outcome(response.FinishReason, last?.Contents.OfType<ErrorContent>().FirstOrDefault()), last?.Text ?? "");
    }

    private static AgentOutcome Outcome(ChatFinishReason? reason, ErrorContent? error) => reason switch
    {
        { } end when end == ChatFinishReason.Length => AgentOutcome.CutOff,
        { } end when end == ChatFinishReason.ContentFilter => AgentOutcome.Refused,
        _ when error is null => AgentOutcome.Completed,
        _ when error.ErrorCode == "Refusal" => AgentOutcome.Refused,
        _ => throw new InvalidOperationException($"The model answered with an error: {error.Message}"),
    };
}
