using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.Mediator.EntityFrameworkCore;

/// <summary>Runs the hooks of one command outcome in a fresh scope; a failure is logged and never reaches the caller.</summary>
/// <param name="scopeFactory">Creates the scope the hooks run in.</param>
/// <param name="logger">Logs hook failures by type name only.</param>
/// <typeparam name="TRequest">The command type.</typeparam>
/// <typeparam name="TResponse">The command response type.</typeparam>
internal sealed partial class OutcomeHooks<TRequest, TResponse>(IServiceScopeFactory scopeFactory, ILogger logger)
{
    /// <summary>Runs every hook of the outcome to its end; the outcome is final, so no cancellation token reaches the hooks.</summary>
    /// <param name="request">The command.</param>
    /// <param name="response">The response the caller receives.</param>
    /// <param name="committed">Whether the command committed, which selects the after-commit or the after-rollback hooks.</param>
    public async ValueTask Run(TRequest request, TResponse response, bool committed)
    {
        var hookKind = committed ? nameof(IAfterCommit<,>) : nameof(IAfterRollback<,>);
        await Guard(
            async () =>
            {
                var scope = scopeFactory.CreateAsyncScope();
                await using var _ = scope.ConfigureAwait(false);

                if (committed)
                {
                    foreach (var hook in scope.ServiceProvider.GetServices<IAfterCommit<TRequest, TResponse>>())
                    {
                        await RunHook(hookKind, hook, async () => await hook.Handle(request, response, CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
                    }

                    return;
                }

                foreach (var hook in scope.ServiceProvider.GetServices<IAfterRollback<TRequest, TResponse>>())
                {
                    await RunHook(hookKind, hook, async () => await hook.Handle(request, response, CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
                }
            },
            errorType => LogHooksUnavailable(logger, typeof(TRequest).Name, hookKind, errorType)).ConfigureAwait(false);
    }

    private async ValueTask RunHook(string hookKind, object hook, Func<ValueTask> handle) =>
        await Guard(handle, errorType => LogHookFailure(logger, typeof(TRequest).Name, hookKind, hook.GetType().Name, errorType)).ConfigureAwait(false);

    [SuppressMessage(
        RuleCategories.Design,
        RuleIds.CA1031,
        Justification = "A failing outcome hook is logged and must never change the committed or failed result.")]
    private static async ValueTask Guard(Func<ValueTask> work, Action<string> logFailure)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logFailure(ex.GetType().FullName ?? ex.GetType().Name);
        }
    }

    [LoggerMessage(2001, LogLevel.Error, "Command {RequestName}: {HookKind} hook {HookType} failed and was ignored. Error type: {ErrorType}.", EventName = "OutcomeHookFailed")]
    private static partial void LogHookFailure(ILogger logger, string requestName, string hookKind, string hookType, string errorType);

    [LoggerMessage(2002, LogLevel.Error, "Command {RequestName}: its {HookKind} hooks could not be resolved or released, which was ignored. Error type: {ErrorType}.", EventName = "OutcomeHooksUnavailable")]
    private static partial void LogHooksUnavailable(ILogger logger, string requestName, string hookKind, string errorType);
}
