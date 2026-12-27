using SharedKernel.Results;

namespace SharedKernel.Android;

/// <summary>
/// The name that selects one phone: the serial that <c>adb devices</c> lists, or the serial of the hardware. It is one argument of
/// adb and one line of its input, so it never starts with <c>-</c> and holds no white space or control character.
/// </summary>
public sealed class AdbSerial
{
    /// <summary>The longest serial accepted.</summary>
    private const int MaxLength = 255;

    private AdbSerial(string value) => Value = value;

    /// <summary>Gets the text.</summary>
    public string Value { get; }

    /// <summary>Gets a value indicating whether adb reaches this transport over the network: by address, or by the name of a discovered service.</summary>
    public bool IsNetwork => IsNetworkTransport(Value);

    /// <summary>Creates a serial from <paramref name="value"/>.</summary>
    /// <param name="value">The candidate text.</param>
    /// <param name="field">The field name used in validation errors.</param>
    /// <returns>The serial, or a validation error that never repeats the text.</returns>
    public static Result<AdbSerial> Create(string? value, string field = "serial")
    {
        if (!string.IsNullOrEmpty(value) && value.Length <= MaxLength && value[0] != '-' && !value.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character)))
        {
            return Result.Ok(new AdbSerial(value));
        }

        const string message = "A serial needs 1 to 255 characters without white space or control characters, and does not start with '-'.";
        return Result.Invalid<AdbSerial>(message, field, message);
    }

    /// <summary>Reports whether adb reaches a listed transport over the network.</summary>
    internal static bool IsNetworkTransport(string serial) =>
        serial.Contains(':', StringComparison.Ordinal) || serial.Contains("._adb", StringComparison.Ordinal);

    /// <summary>Returns the text.</summary>
    public override string ToString() => Value;
}
