using System.Runtime.ExceptionServices;
using Microsoft.Extensions.AI;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.AI.Agents;

/// <summary>Runs agents: it asks the model, runs the tools that the model asks for, and repeats until the agent is done or a limit is reached.</summary>
/// <param name="client">The model.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class AgentRunner(IChatClient client, TimeProvider timeProvider)
{
    private static readonly TimeSpan MostTime = TimeSpan.FromDays(1);

    /// <summary>Runs one session from its start to its end. An exception of the model, the log or a tool ends it, after the log got the reason.</summary>
    /// <param name="assignment">What to do.</param>
    /// <param name="log">Where every step is kept.</param>
    /// <param name="cancellationToken">Cancels the session.</param>
    /// <returns>How it ended. A limit is a result.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A limit is not positive, the time is longer than a day, or a tool waits for an approval.</exception>
    /// <exception cref="AggregateException">The session failed, and the log could not keep the reason.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public async Task<AgentResult> Run(AgentAssignment assignment, IAgentLog log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(log);
        var limits = assignment.Limits;
        if (limits is not { Rounds: > 0, Tokens: > 0, FailedCalls: > 0 } || limits.Time <= TimeSpan.Zero || limits.Time > MostTime)
        {
            throw new ArgumentException("Every limit must be positive, and the time at most a day.", nameof(assignment));
        }

        if (assignment.Tools.FirstOrDefault(static tool => tool.GetService<ApprovalRequiredAIFunction>() is not null) is { } waiting)
        {
            throw new ArgumentException($"The tool '{waiting.Name}' waits for an approval, and nobody is there to give it.", nameof(assignment));
        }

        using var time = new CancellationTokenSource(limits.Time, timeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, time.Token);
        var progress = new SessionProgress(limits, log, timeProvider);
        try
        {
            await progress.Add(AgentEventKind.Instructions, assignment.Instructions, either.Token).ConfigureAwait(false);
            await progress.Add(AgentEventKind.Prompt, assignment.Prompt, either.Token).ConfigureAwait(false);
            var (outcome, answer) = await AgentLoop.Run(client, assignment, progress, either.Token).ConfigureAwait(false);
            return await End(progress, outcome, answer).ConfigureAwait(false);
        }
        catch (AgentStopException stop) when (stop.Outcome is { } outcome)
        {
            return await End(progress, outcome, "").ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (time.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return await End(progress, AgentOutcome.TimeLimit, "").ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await progress.Add(AgentEventKind.End, "Canceled", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception exception)
        {
            var cause = progress.Failure ?? exception;
            await Fail(progress, cause).ConfigureAwait(false);
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
    }

    private static async Task Fail(SessionProgress progress, Exception cause)
    {
        try
        {
            await progress.Add(AgentEventKind.Error, $"{cause.GetType().Name}: {cause.Message}", CancellationToken.None).ConfigureAwait(false);
            await progress.Add(AgentEventKind.End, "Failed", CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception.ShouldHandleAsFailure(CancellationToken.None))
        {
            throw new AggregateException("The session failed, and the log could not keep the reason.", cause, exception);
        }
    }

    private static async Task<AgentResult> End(SessionProgress progress, AgentOutcome outcome, string answer)
    {
        await progress.Add(AgentEventKind.End, outcome.ToString(), CancellationToken.None).ConfigureAwait(false);
        return new AgentResult(outcome, answer, progress.Rounds, progress.InputTokens, progress.OutputTokens);
    }
}
