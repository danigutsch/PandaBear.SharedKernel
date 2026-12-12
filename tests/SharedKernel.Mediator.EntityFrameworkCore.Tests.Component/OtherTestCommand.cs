namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>A test command that returns an integer and is handled against OtherTestDbContext.</summary>
internal sealed record OtherTestCommand : ICommand<int>;
