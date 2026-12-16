namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>A payload whose number does not fit a decimal.</summary>
/// <param name="Value">The number.</param>
internal sealed record BigNumberPayload(double Value);
