namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Duplex stream command that consumes a stream of ints and produces a stream of strings.
/// </summary>
/// <param name="Items">The input stream the handler enumerates.</param>
internal sealed record TestDuplexStreamCommand(IAsyncEnumerable<int> Items) : IDuplexStreamCommand<int, string>;
