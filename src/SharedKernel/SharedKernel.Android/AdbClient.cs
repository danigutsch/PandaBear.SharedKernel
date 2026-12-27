using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Android;

/// <summary>
/// Runs the adb program of this machine. It never authorizes a phone, and every call to a phone names it with <c>-s</c>, so adb cannot
/// choose another one. Failures are exceptions whose messages hold no serial, no address and no output of the phone.
/// </summary>
public sealed class AdbClient
{
    private const int MaxErrorBytes = 128 * 1024;
    private const int MaxListBytes = 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly string _executable;
    private readonly AdbRun _run;

    /// <summary>Creates a client for one adb program. A call that takes longer than two minutes fails.</summary>
    /// <param name="executable">The absolute path of adb.</param>
    /// <exception cref="ArgumentNullException"><paramref name="executable"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="executable"/> is not an absolute path.</exception>
    public AdbClient(string executable)
        : this(executable, Run)
    {
    }

    /// <summary>Creates a client whose calls go to <paramref name="run"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="executable"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="executable"/> is not an absolute path.</exception>
    internal AdbClient(string executable, AdbRun run)
    {
        ArgumentNullException.ThrowIfNull(executable);
        if (!Path.IsPathFullyQualified(executable))
        {
            throw new ArgumentException("The adb program must be an absolute path.", nameof(executable));
        }

        _executable = executable;
        _run = run;
    }

    /// <summary>Finds <c>adb</c>, or <c>adb.exe</c> of a Windows host under WSL, in the absolute directories of <c>PATH</c>.</summary>
    /// <param name="executableResolver">Finds the program.</param>
    /// <exception cref="ArgumentNullException"><paramref name="executableResolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No such program exists.</exception>
    public static AdbClient Find(IExecutableResolver executableResolver)
    {
        ArgumentNullException.ThrowIfNull(executableResolver);
        return new AdbClient(
            executableResolver.Find("adb") ?? executableResolver.Find("adb.exe")
            ?? throw new InvalidOperationException("adb is not installed: no absolute PATH directory contains it."));
    }

    /// <summary>Opens the phone with this serial when adb reports it as authorized and online.</summary>
    /// <param name="serial">The serial that <c>adb devices</c> lists.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serial"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The phone is absent, offline or not authorized. No other phone is tried.</exception>
    /// <exception cref="TimeoutException">adb did not answer in time.</exception>
    public async Task<AdbDevice> Open(AdbSerial serial, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serial);
        var state = await Invoke(["-s", serial.Value, "get-state"], default, MaxListBytes, cancellationToken).ConfigureAwait(false);
        return state.ExitCode == 0 && state.Output.Trim() == "device"
            ? new AdbDevice(this, serial)
            : throw new InvalidOperationException("The selected phone is not attached, not online or not authorized.");
    }

    /// <summary>
    /// Selects the phone to read: the one with <paramref name="serial"/>, else the only attached one. Several attached transports count as one
    /// phone when they report the same hardware serial, which must not be a placeholder; the USB transport is then used. When nothing is attached, the endpoints of
    /// <paramref name="settings"/> are tried in order. A phone on the network is neither connected nor asked for anything unless <paramref name="settings"/> name
    /// its hardware serial.
    /// </summary>
    /// <param name="settings">The endpoints and the expected phone.</param>
    /// <param name="serial">The transport or endpoint to use, or <see langword="null"/>.</param>
    /// <param name="connect">Whether <c>adb connect</c> may run. Without it a configured endpoint is only reported.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The attached phones differ and no serial selects one, a phone on the network has no expected hardware serial, or adb failed.</exception>
    /// <exception cref="TimeoutException">adb did not answer in time.</exception>
    public async Task<PhoneSelection> Select(AdbSettings settings, AdbSerial? serial, bool connect, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var attached = await Attached(cancellationToken).ConfigureAwait(false);
        if (attached.Length == 0)
        {
            var candidates = await Candidates(settings, serial, cancellationToken).ConfigureAwait(false);
            RequireHardware(settings, candidates);
            if (candidates.Length > 0 && !connect)
            {
                return PhoneSelection.Waiting;
            }

            foreach (var candidate in candidates)
            {
                _ = await Invoke(["connect", candidate], default, MaxListBytes, cancellationToken).ConfigureAwait(false);
                var connected = await Attached(cancellationToken).ConfigureAwait(false);
                if (connected.Contains(candidate, StringComparer.Ordinal))
                {
                    return await Selected(candidate, cancellationToken).ConfigureAwait(false);
                }
            }

            return PhoneSelection.Missing;
        }

        RequireHardware(settings, serial is null ? attached : attached.Where(transport => transport == serial.Value));
        if (serial is not null)
        {
            return attached.Contains(serial.Value, StringComparer.Ordinal)
                ? await Selected(serial.Value, cancellationToken).ConfigureAwait(false)
                : PhoneSelection.Missing;
        }

        // WHY: Without an expected phone nothing may run on the network, not even the question for its serial. RequireHardware left a USB one.
        string[] usable = settings.HardwareSerial is null ? [.. attached.Where(static transport => !AdbSerial.IsNetworkTransport(transport))] : attached;
        await RequireOnePhone(usable, cancellationToken).ConfigureAwait(false);
        return await Selected(
            usable.OrderBy(AdbSerial.IsNetworkTransport).ThenBy(static name => name, StringComparer.Ordinal).First(),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs adb and decodes its output.</summary>
    /// <exception cref="InvalidOperationException">The output is not UTF-8 or larger than the limit.</exception>
    internal async Task<AdbShellOutput> Invoke(IReadOnlyList<string> arguments, ReadOnlyMemory<byte> input, int maxOutputBytes, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(_executable) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        ProcessEnvironment.RemoveForgeTokens(startInfo);
        var result = await _run(startInfo, input, maxOutputBytes, cancellationToken).ConfigureAwait(false);
        try
        {
            return new AdbShellOutput(result.ExitCode, StrictUtf8.GetString(result.StandardOutput.Span), result.StandardError);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidOperationException("The phone sent text that is not UTF-8.", exception);
        }
    }

    private static async Task<CapturedProcessOutput> Run(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, int maxOutputBytes, CancellationToken cancellationToken) =>
        await new BoundedProcessRunner().Capture(startInfo, input, maxOutputBytes, MaxErrorBytes, cancellationToken).ConfigureAwait(false);

    private async Task<PhoneSelection> Selected(string serial, CancellationToken cancellationToken) =>
        new(PhoneSelectionStatus.Attached, await Open(Parse(serial), cancellationToken).ConfigureAwait(false));

    /// <summary>Requires an expected phone when only the network leads to one. Whoever answers at an address could otherwise be read or changed.</summary>
    private static void RequireHardware(AdbSettings settings, IEnumerable<string> transports)
    {
        if (settings.HardwareSerial is null && transports.ToArray() is { Length: > 0 } names && names.All(AdbSerial.IsNetworkTransport))
        {
            throw new InvalidOperationException("adb reaches the phone over the network, so its hardware serial is required: adb.hardwareSerial of the configuration, or --device-id.");
        }
    }

    private static AdbSerial Parse(string serial)
    {
        var parsed = AdbSerial.Create(serial);
        return parsed.IsSuccess ? parsed.Value : throw new InvalidOperationException("adb lists a phone whose serial cannot be used.");
    }

    private async Task<string[]> Attached(CancellationToken cancellationToken)
    {
        var devices = await Invoke(["devices"], default, MaxListBytes, cancellationToken).ConfigureAwait(false);
        return devices.ExitCode != 0
            ? throw new InvalidOperationException("adb could not list the attached phones.")
            : [.. devices.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(static line => line.Split('\t'))
                .Where(static fields => fields is [_, "device"])
                .Select(static fields => fields[0])
                .Distinct(StringComparer.Ordinal)];
    }

    private async Task<string[]> Candidates(AdbSettings settings, AdbSerial? serial, CancellationToken cancellationToken)
    {
        var services = string.Empty;
        if (settings.MdnsHost is not null)
        {
            var discovery = await Invoke(["mdns", "services"], default, MaxListBytes, cancellationToken).ConfigureAwait(false);
            services = discovery.ExitCode == 0 ? discovery.Output : string.Empty;
        }

        return [.. PhoneEndpoints.Candidates(settings, services).Where(endpoint => serial is null || serial.Value == endpoint)];
    }

    private async Task RequireOnePhone(string[] attached, CancellationToken cancellationToken)
    {
        if (attached.Length == 1)
        {
            return;
        }

        HashSet<string> hardware = new(StringComparer.Ordinal);
        foreach (var serial in attached)
        {
            var device = await Open(Parse(serial), cancellationToken).ConfigureAwait(false);
            hardware.Add(await device.ReadHardwareSerial(cancellationToken).ConfigureAwait(false));
        }

        if (hardware.Count != 1 || hardware.Any(PhoneHardware.IsPlaceholder))
        {
            throw new InvalidOperationException("Several phones are attached. Select one with its serial.");
        }
    }
}
