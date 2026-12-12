using SharedKernel.Results;

namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>Command used by the result transaction behavior tests.</summary>
internal sealed record ResultTransactionCommand : ICommand<Result>;
