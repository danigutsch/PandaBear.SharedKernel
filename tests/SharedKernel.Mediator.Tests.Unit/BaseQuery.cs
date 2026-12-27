namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Non-sealed string query that DerivedQuery inherits from, used to check how inherited request contracts resolve.
/// </summary>
internal class BaseQuery : IQuery<string>;
