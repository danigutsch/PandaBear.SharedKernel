using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>Records the outcomes it is told about, and then fails when asked to.</summary>
/// <param name="outcomes">Receives the outcomes in call order.</param>
/// <param name="fails">Whether the hook throws after recording.</param>
internal sealed class RecordingOutcomeHook(List<string> outcomes, bool fails)
    : IAfterCommit<ResultTransactionCommand, Result>, IAfterRollback<ResultTransactionCommand, Result>
{
    async ValueTask IAfterCommit<ResultTransactionCommand, Result>.Handle(ResultTransactionCommand request, Result response, CancellationToken ct) =>
        await Record("committed");

    async ValueTask IAfterRollback<ResultTransactionCommand, Result>.Handle(ResultTransactionCommand request, Result response, CancellationToken ct) =>
        await Record("rolled back");

    private ValueTask Record(string outcome)
    {
        outcomes.Add(outcome);
        return fails ? ValueTask.FromException(new InvalidOperationException("hook failed")) : ValueTask.CompletedTask;
    }
}
