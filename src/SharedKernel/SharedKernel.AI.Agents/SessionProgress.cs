using Microsoft.Extensions.AI;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.AI.Agents;

/// <summary>Keeps the steps of one session, and ends it when a limit is reached.</summary>
internal sealed class SessionProgress(AgentLimits limits, IAgentLog log, TimeProvider clock)
{
    private int _steps;
    private int _failedCalls;

    /// <summary>Gets how many times the model was asked.</summary>
    internal int Rounds { get; private set; }

    /// <summary>Gets how many tokens the models read.</summary>
    internal long InputTokens { get; private set; }

    /// <summary>Gets how many tokens the models wrote.</summary>
    internal long OutputTokens { get; private set; }

    /// <summary>Gets what broke in a tool, the model or the log.</summary>
    internal Exception? Failure { get; private set; }

    /// <summary>Gets the clock.</summary>
    internal TimeProvider Clock => clock;

    /// <summary>Keeps a step.</summary>
    internal async Task Add(AgentEventKind kind, string text, CancellationToken ct) => await Add(new AgentEvent(0, default, kind, text), ct).ConfigureAwait(false);

    /// <summary>Keeps a step. Its number and time are set here.</summary>
    internal async Task Add(AgentEvent entry, CancellationToken ct) =>
        await log.Append(
            entry with
            {
                Number = ++_steps,
                Time = clock.GetUtcNow(),
                Text = SessionText.Clean(entry.Text),
                Tool = entry.Tool is { } tool ? SessionText.Clean(tool) : null,
                CallId = entry.CallId is { } id ? SessionText.Clean(id) : null,
                Model = entry.Model is { } model ? SessionText.Clean(model) : null,
            },
            ct).ConfigureAwait(false);

    /// <summary>Does something inside of the traces. They get the message of an exception, which can hold private text, so it takes another way out.</summary>
    /// <exception cref="AgentStopException">It failed, and <see cref="Failure"/> says why.</exception>
    /// <exception cref="OperationCanceledException">The session was canceled, or its time is up.</exception>
    internal async Task<T> Guard<T>(Func<Task<T>> action, CancellationToken ct)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not AgentStopException && exception.ShouldHandleAsFailure(ct))
        {
            if (exception.InnerException is OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();
            }

            Failure = exception;
            throw new AgentStopException();
        }
    }

    /// <summary>Counts a round.</summary>
    /// <exception cref="AgentStopException">There is none left.</exception>
    internal void StartRound()
    {
        if (Rounds >= limits.Rounds)
        {
            throw new AgentStopException { Outcome = AgentOutcome.RoundLimit };
        }

        if (InputTokens + OutputTokens >= limits.Tokens)
        {
            throw new AgentStopException { Outcome = AgentOutcome.TokenLimit };
        }

        Rounds++;
    }

    /// <summary>Keeps the answer of a model, also when the time is up by then.</summary>
    internal async Task AddAnswer(ChatResponse response, TimeSpan duration, CancellationToken ct)
    {
        InputTokens += response.Usage?.InputTokenCount ?? 0;
        OutputTokens += response.Usage?.OutputTokenCount ?? 0;
        await Keep(
            new AgentEvent(0, default, AgentEventKind.ModelCall, "")
            {
                Model = response.ModelId,
                InputTokens = response.Usage?.InputTokenCount,
                OutputTokens = response.Usage?.OutputTokenCount,
                Duration = duration,
            }).ConfigureAwait(false);
        foreach (var content in response.Messages.SelectMany(static message => message.Contents))
        {
            if (Step(content) is { } step)
            {
                await Keep(step).ConfigureAwait(false);
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    /// <summary>Keeps the answer of a tool, also when the time is up by then.</summary>
    /// <exception cref="AgentStopException">Too many calls in a row failed.</exception>
    internal async Task AddResult(AgentEvent result, CancellationToken ct)
    {
        await Keep(result).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        _failedCalls = result.IsError ? _failedCalls + 1 : 0;
        if (_failedCalls >= limits.FailedCalls)
        {
            throw new AgentStopException { Outcome = AgentOutcome.RepeatedErrors };
        }
    }

    private static AgentEvent? Step(AIContent content) => content switch
    {
        TextReasoningContent { Text.Length: > 0 } reasoning => new(0, default, AgentEventKind.Reasoning, reasoning.Text),
        TextContent { Text.Length: > 0 } text => new(0, default, AgentEventKind.Answer, text.Text),
        FunctionCallContent call => new(0, default, AgentEventKind.ToolCall, SessionText.Arguments(call.Arguments)) { Tool = call.Name, CallId = call.CallId },
        ErrorContent error => new(0, default, AgentEventKind.Answer, error.Message),
        TextReasoningContent or TextContent or UsageContent => null,
        _ => new(0, default, AgentEventKind.Answer, SessionText.Name(content)),
    };

    private async Task Keep(AgentEvent entry) =>
        await Guard(
            async () =>
            {
                await Add(entry, CancellationToken.None).ConfigureAwait(false);
                return true;
            },
            CancellationToken.None).ConfigureAwait(false);
}
