namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Duplex stream query that takes a stream of ints and yields a stream of strings.
/// </summary>
/// <param name="Items">The input stream the handler enumerates.</param>
internal sealed record TestDuplexStreamQuery(IAsyncEnumerable<int> Items) : IDuplexStreamQuery<int, string>;
