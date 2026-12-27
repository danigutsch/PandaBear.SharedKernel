namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Command with no response used to check that command contracts are discovered as requests.
/// </summary>
internal sealed record TestCommand : ICommand;
