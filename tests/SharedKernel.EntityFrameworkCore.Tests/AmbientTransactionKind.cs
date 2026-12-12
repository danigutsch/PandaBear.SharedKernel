namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>How a caller of the idempotency store owns the transaction its work runs in.</summary>
public enum AmbientTransactionKind
{
    /// <summary>A transaction begun on the context, which saves behind savepoints.</summary>
    Context,

    /// <summary>A transaction begun on a context that saves without savepoints.</summary>
    ContextWithoutSavepoints,

    /// <summary>A <see cref="System.Transactions.Transaction"/> that the connection joined, where the context saves without savepoints.</summary>
    Enlisted,
}
