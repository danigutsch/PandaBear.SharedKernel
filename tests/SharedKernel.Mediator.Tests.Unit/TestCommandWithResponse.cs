namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Command whose response is an int, used to check the response type resolved from a command contract.
/// </summary>
internal sealed record TestCommandWithResponse : ICommand<int>;
