namespace SharedKernel.Inventory.Tool;

/// <summary>The verdict of one check: what was proven, or why it is not proven.</summary>
/// <param name="Passed">Whether the check proved what it claims.</param>
/// <param name="Message">The line to print, without the <c>OK</c> or <c>FAIL</c> prefix.</param>
internal sealed record SmokeVerdict(bool Passed, string Message)
{
    /// <summary>Creates a passing verdict.</summary>
    internal static SmokeVerdict Pass(string message) => new(true, message);

    /// <summary>Creates a failing verdict; anything that is not proven is a failure.</summary>
    internal static SmokeVerdict Fail(string message) => new(false, message);
}
