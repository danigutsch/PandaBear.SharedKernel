namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Stream command that consumes a client stream of ints and returns a single string.
/// </summary>
/// <param name="Items">The input stream the handler enumerates.</param>
internal sealed record TestStreamCommand(IAsyncEnumerable<int> Items) : IStreamCommand<int, string>;
