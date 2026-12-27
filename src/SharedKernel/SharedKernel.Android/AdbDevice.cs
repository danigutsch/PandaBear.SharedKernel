using System.Text;

namespace SharedKernel.Android;

/// <summary>One authorized phone. Every call names its serial. Data reaches a script only on standard input, never in the text of the script.</summary>
public sealed class AdbDevice
{
    private const string Guard = "IFS= read -r expected\n" + PhoneHardware.Check + "\n";

    private readonly AdbClient _client;
    private readonly string? _hardwareSerial;

    /// <summary>Wraps a phone that adb reported as authorized.</summary>
    internal AdbDevice(AdbClient client, AdbSerial serial, string? hardwareSerial = null)
    {
        _client = client;
        Serial = serial;
        _hardwareSerial = hardwareSerial;
    }

    /// <summary>Gets the serial that selects the phone.</summary>
    public AdbSerial Serial { get; }

    /// <summary>
    /// Returns the same phone with a check: every script first compares the serial that the phone reports for its hardware, in the shell that then does the
    /// work. A phone that took the place of the expected one is neither read nor changed.
    /// </summary>
    /// <param name="hardwareSerial">The expected value of <c>getprop ro.serialno</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hardwareSerial"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="hardwareSerial"/> is a placeholder that many phones report.</exception>
    public AdbDevice Require(AdbSerial hardwareSerial)
    {
        ArgumentNullException.ThrowIfNull(hardwareSerial);
        return PhoneHardware.IsPlaceholder(hardwareSerial.Value)
            ? throw new ArgumentException("The hardware serial is a placeholder and does not identify a phone.", nameof(hardwareSerial))
            : new AdbDevice(_client, Serial, hardwareSerial.Value);
    }

    /// <summary>Reports whether a serial can identify one phone. Placeholders such as <c>unknown</c>, which many phones report, cannot.</summary>
    /// <param name="hardwareSerial">The value of <c>getprop ro.serialno</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="hardwareSerial"/> is <see langword="null"/>.</exception>
    public static bool IsHardwareSerial(AdbSerial hardwareSerial)
    {
        ArgumentNullException.ThrowIfNull(hardwareSerial);
        return !PhoneHardware.IsPlaceholder(hardwareSerial.Value);
    }

    /// <summary>Runs a script in the shell of the phone, without a terminal.</summary>
    /// <param name="script">The fixed text of the script. Never put data in it: the phone would run it.</param>
    /// <param name="standardInput">The data of the script.</param>
    /// <param name="maxOutputBytes">The largest output accepted.</param>
    /// <param name="cancellationToken">Cancels the script.</param>
    /// <returns>The exit code and the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxOutputBytes"/> is not positive.</exception>
    /// <exception cref="InvalidOperationException">The output is not UTF-8 or larger than the limit, or another phone answers than the required one.</exception>
    /// <exception cref="TimeoutException">The script did not end in time.</exception>
    internal async Task<AdbShellOutput> Run(string script, ReadOnlyMemory<byte> standardInput, int maxOutputBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxOutputBytes);
        if (_hardwareSerial is null)
        {
            return await _client.Invoke(["-s", Serial.Value, "shell", "-T", script], standardInput, maxOutputBytes, cancellationToken).ConfigureAwait(false);
        }

        byte[] input = [.. Encoding.UTF8.GetBytes(_hardwareSerial + "\n"), .. standardInput.Span];
        var result = await _client.Invoke(["-s", Serial.Value, "shell", "-T", Guard + script], input, maxOutputBytes, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == PhoneHardware.OtherPhone ? throw PhoneHardware.Replaced() : result;
    }

    /// <summary>Runs a script like <see cref="Run"/> and returns its output when it succeeds.</summary>
    /// <param name="script">The fixed text of the script.</param>
    /// <param name="standardInput">The data of the script.</param>
    /// <param name="maxOutputBytes">The largest output accepted.</param>
    /// <param name="cancellationToken">Cancels the script.</param>
    /// <returns>The standard output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxOutputBytes"/> is not positive.</exception>
    /// <exception cref="IOException">The script failed. The message holds nothing that the phone said.</exception>
    /// <exception cref="InvalidOperationException">The output is not UTF-8 or larger than the limit.</exception>
    /// <exception cref="TimeoutException">The script did not end in time.</exception>
    internal async Task<string> Read(string script, ReadOnlyMemory<byte> standardInput, int maxOutputBytes, CancellationToken cancellationToken)
    {
        var result = await Run(script, standardInput, maxOutputBytes, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Output : throw new IOException("The phone refused or could not complete a request.");
    }

    /// <summary>Reads the serial that the phone reports for its hardware. It proves that two answers come from one phone, not which phone it is.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="IOException">The phone could not be read.</exception>
    public async Task<string> ReadHardwareSerial(CancellationToken cancellationToken)
    {
        var serial = await Read("getprop ro.serialno", default, 1024, cancellationToken).ConfigureAwait(false);
        return serial.Trim();
    }
}
