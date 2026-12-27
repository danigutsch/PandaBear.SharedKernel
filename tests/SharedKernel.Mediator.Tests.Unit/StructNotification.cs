namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Value-type notification published to struct handlers in contract tests.
/// </summary>
internal readonly record struct StructNotification : INotification;
