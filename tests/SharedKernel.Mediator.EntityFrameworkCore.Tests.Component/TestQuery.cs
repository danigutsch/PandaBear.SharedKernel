namespace SharedKernel.Mediator.EntityFrameworkCore.Tests.Component;

/// <summary>A test query that returns an integer, used to show queries skip transactions.</summary>
internal sealed record TestQuery : IQuery<int>;
