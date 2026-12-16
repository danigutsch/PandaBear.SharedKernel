namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>A payload with nested objects, an array and decimals.</summary>
/// <param name="Name">The payload name.</param>
/// <param name="Amount">The total amount.</param>
/// <param name="Lines">The lines.</param>
internal sealed record PaymentPayload(string Name, decimal Amount, PaymentLine[] Lines);
