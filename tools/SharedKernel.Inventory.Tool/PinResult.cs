namespace SharedKernel.Inventory.Tool;

/// <summary>The outcome of reading a listener pin back out of the file that applies it.</summary>
/// <param name="Error">Why the pin is not proven, or <see langword="null"/> when it is.</param>
/// <param name="Actual">The address the file pins, printable, or <see langword="null"/> when it was not read.</param>
internal sealed record PinResult(string? Error, string? Actual)
{
    /// <summary>Creates a result that is not proven.</summary>
    internal static PinResult Fail(string error) => new(error, null);
}
