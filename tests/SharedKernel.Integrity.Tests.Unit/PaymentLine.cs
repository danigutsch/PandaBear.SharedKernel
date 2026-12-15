namespace SharedKernel.Integrity.Tests.Unit;

/// <summary>A line of a payment payload.</summary>
/// <param name="Name">The line name.</param>
/// <param name="Amount">The line amount.</param>
internal sealed record PaymentLine(string Name, decimal Amount);
