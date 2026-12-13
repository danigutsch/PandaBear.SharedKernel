using SharedKernel.Mediator.EntityFrameworkCore;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Records outcome hook calls and can be told to fail.
/// </summary>
internal sealed class ResultTransactionTestHooks
    : IAfterCommit<ResultTransactionTestCommand, Result>, IAfterRollback<ResultTransactionTestCommand, Result>
{
    private readonly List<string> calls = [];

    /// <summary>Gets the recorded hook names in call order.</summary>
    public IReadOnlyList<string> Calls => calls;

    /// <summary>Gets or sets a value indicating whether the hooks throw after recording the call.</summary>
    public bool Throw { get; set; }

    /// <summary>Gets or sets the message of the exception the hooks throw, which the exception also carries as an inner exception.</summary>
    public string FailureMessage { get; set; } = "hook failed";

    /// <summary>Gets or sets the action the hooks run first, before they observe their cancellation token.</summary>
    public Action? OnCall { get; set; }

    async ValueTask IAfterCommit<ResultTransactionTestCommand, Result>.Handle(ResultTransactionTestCommand request, Result response, CancellationToken ct) =>
        await Record("commit", ct);

    async ValueTask IAfterRollback<ResultTransactionTestCommand, Result>.Handle(ResultTransactionTestCommand request, Result response, CancellationToken ct) =>
        await Record("rollback", ct);

    private ValueTask Record(string name, CancellationToken ct)
    {
        OnCall?.Invoke();
        ct.ThrowIfCancellationRequested();
        calls.Add(name);
        return Throw ? throw new InvalidOperationException(FailureMessage, new ArgumentException(FailureMessage)) : ValueTask.CompletedTask;
    }
}
