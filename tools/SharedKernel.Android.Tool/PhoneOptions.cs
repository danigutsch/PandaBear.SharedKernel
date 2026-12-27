using System.CommandLine;
using SharedKernel.Secrets.Tool;

namespace SharedKernel.Android.Tool;

/// <summary>Options that several commands have.</summary>
internal static class PhoneOptions
{
    /// <summary>Creates <c>--adb</c>.</summary>
    public static Option<string?> Adb(string workingDirectory) => new FileOption("--adb", workingDirectory) { Description = "The adb program. Without it adb, or adb.exe under WSL, is taken from PATH." };

    /// <summary>Creates <c>--serial</c>.</summary>
    public static Option<string> Serial() => new("--serial") { Description = "The phone, as adb devices lists it. No other phone is used.", HelpName = "serial", Required = true };

    /// <summary>Creates <c>--secrets-root</c>.</summary>
    public static Option<string?> SecretsRoot(string workingDirectory, bool isRequired) => new DirectoryOption("--secrets-root", workingDirectory)
    {
        Description = "The repository with the encrypted documents that the configuration names.",
        Required = isRequired,
    };

    /// <summary>Creates <c>--rules-root</c>.</summary>
    public static Option<string?> RulesRoot(string workingDirectory) => new DirectoryOption("--rules-root", workingDirectory)
    {
        Description = "A reviewed checkout whose .config/sharedkernel-secrets.json decides about recipients. Without it the rules come from --secrets-root, so whoever can change that repository can also change the recipients.",
    };

    /// <summary>Creates <c>--device-id</c>.</summary>
    public static Option<string?> DeviceId() => new("--device-id")
    {
        Description = "The serial that the phone must report for its hardware (getprop ro.serialno). Replaces adb.hardwareSerial of the configuration. A phone on the network needs one of them.",
        HelpName = "serial",
    };

    /// <summary>Returns the settings with the phone that the command line names, before any phone is called.</summary>
    /// <exception cref="InvalidOperationException">The text is not a serial, or it is a placeholder.</exception>
    public static AdbSettings Expecting(AdbSettings settings, string? deviceId)
    {
        CheckHardware(deviceId);
        return deviceId is null ? settings : settings.WithHardwareSerial(ToSerial(deviceId, "--device-id"));
    }

    /// <summary>Opens a phone, with a check of its hardware when the settings name one. A phone on the network needs that, and without it adb is not called.</summary>
    /// <exception cref="InvalidOperationException">The serial leads over the network and no hardware serial is expected, or the phone is absent.</exception>
    public static async Task<AdbDevice> Open(AdbClient adb, AdbSerial serial, AdbSettings settings, CancellationToken cancellationToken) =>
        serial.IsNetwork && settings.HardwareSerial is null
            ? throw new InvalidOperationException("A phone on the network needs --device-id, or adb.hardwareSerial in the configuration.")
            : WithHardware(await adb.Open(serial, cancellationToken).ConfigureAwait(false), settings);

    /// <summary>Returns an opened phone with a check of its hardware when the settings name one.</summary>
    public static AdbDevice WithHardware(AdbDevice device, AdbSettings settings) =>
        settings.HardwareSerial is { } serial ? device.Require(ToSerial(serial, "--device-id")) : device;

    /// <summary>Refuses a <c>--device-id</c> that names no phone, before any phone is called.</summary>
    /// <exception cref="InvalidOperationException">The text is not a serial, or it is a placeholder.</exception>
    public static void CheckHardware(string? deviceId)
    {
        if (deviceId is not null && !AdbDevice.IsHardwareSerial(ToSerial(deviceId, "--device-id")))
        {
            throw new InvalidOperationException("--device-id: the serial is a placeholder that many phones report.");
        }
    }

    /// <summary>Creates <c>--state</c>.</summary>
    public static Option<string?> State(string workingDirectory, string content) => new DirectoryOption("--state", workingDirectory)
    {
        Description = $"The owner-only directory with {content}. Keep it outside the repositories.",
        Required = true,
    };

    /// <summary>Returns the serial of an option.</summary>
    /// <exception cref="InvalidOperationException">The text is not a serial.</exception>
    public static AdbSerial ToSerial(string value, string option)
    {
        var serial = AdbSerial.Create(value);
        return serial.IsSuccess ? serial.Value : throw new InvalidOperationException($"{option}: {serial.ErrorDetails.Detail}");
    }
}
