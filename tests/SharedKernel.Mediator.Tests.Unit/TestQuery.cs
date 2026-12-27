namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Plain string query used for pipeline behavior and dispatch tests.
/// </summary>
internal sealed record TestQuery : IQuery<string>;
