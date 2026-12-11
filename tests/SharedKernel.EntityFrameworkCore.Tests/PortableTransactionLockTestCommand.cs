using SharedKernel.CodeAnalysis;
using SharedKernel.Mediator;
using SharedKernel.Mediator.Transactions;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>A command that declares locks through the persistence-free mediator contract.</summary>
/// <param name="TransactionLocks">The advisory lock names.</param>
[RuleExemption("SKMED001", "This fixture invokes the transaction behavior directly.")]
internal sealed record PortableTransactionLockTestCommand(IReadOnlyList<string> TransactionLocks) : ICommand<Result>, ITransactionLockDeclaration;
