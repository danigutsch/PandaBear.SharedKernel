namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Stream query with no input stream that yields string items.
/// </summary>
internal sealed record TestStreamQuery : IStreamQuery<string>;
