namespace SharedKernel.Aspire.CodeFixes.Tests.Unit;

/// <summary>The result of an applied Aspire code fix.</summary>
/// <param name="UpdatedText">The text of the main document after the fix.</param>
internal sealed record AppliedFix(string UpdatedText);
