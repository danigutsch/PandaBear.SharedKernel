namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Stream query that takes a stream of ints as input and yields strings.
/// </summary>
/// <param name="Items">The input stream the handler enumerates.</param>
internal sealed record TestStreamInputQuery(IAsyncEnumerable<int> Items) : IStreamQuery<int, string>;
