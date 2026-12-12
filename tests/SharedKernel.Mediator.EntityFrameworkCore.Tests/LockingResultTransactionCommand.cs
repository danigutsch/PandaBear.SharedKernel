using SharedKernel.Mediator.Transactions;
using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests;

/// <summary>Command that declares a transaction lock.</summary>
internal sealed record LockingResultTransactionCommand : ICommand<Result>, ITransactionLockDeclaration
{
    /// <inheritdoc />
    public IReadOnlyList<string> TransactionLocks => ["orders"];
}
