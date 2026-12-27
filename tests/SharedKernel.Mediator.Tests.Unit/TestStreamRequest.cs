namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Stream request producing string items, handled by TestStreamHandler.
/// </summary>
internal sealed record TestStreamRequest : IStreamRequest<string>;
