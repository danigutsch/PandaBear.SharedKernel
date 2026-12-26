using System.CommandLine;

namespace SharedKernel.Android.Tool;

/// <summary>Options that several commands have.</summary>
internal static class PhoneOptions
{
    /// <summary>Creates <c>--adb</c>.</summary>
    public static Option<string?> Adb() => new("--adb") { Description = "The adb program. Without it adb, or adb.exe under WSL, is taken from PATH.", HelpName = "path" };

    /// <summary>Creates <c>--serial</c>.</summary>
    public static Option<string> Serial() => new("--serial") { Description = "The phone, as adb devices lists it. No other phone is used.", HelpName = "serial", Required = true };

    /// <summary>Creates <c>--secrets-root</c>.</summary>
    public static Option<string?> SecretsRoot(bool isRequired) => new("--secrets-root")
    {
        Description = "The repository with the encrypted documents that the configuration names.",
        HelpName = "path",
        Required = isRequired,
    };

    /// <summary>Creates <c>--rules-root</c>.</summary>
    public static Option<string?> RulesRoot() => new("--rules-root")
    {
        Description = "A reviewed checkout whose .config/sharedkernel-secrets.json decides about recipients. Without it the rules come from --secrets-root, so whoever can change that repository can also change the recipients.",
        HelpName = "path",
    };

    /// <summary>Creates <c>--device-id</c>.</summary>
    public static Option<string?> DeviceId() => new("--device-id")
    {
        Description = "The serial that the phone must report for its hardware (getprop ro.serialno). Replaces adb.hardwareSerial of the configuration.",
        HelpName = "serial",
    };

    /// <summary>Returns the phone with a check of its hardware when the command line or the configuration names one.</summary>
    /// <exception cref="InvalidOperationException">The text is not a serial.</exception>
    /// <exception cref="ArgumentException">The serial is a placeholder.</exception>
    public static AdbDevice WithHardware(AdbDevice device, string? deviceId, AdbSettings settings) =>
        (deviceId ?? settings.HardwareSerial) is { } serial ? device.Require(ToSerial(serial, "--device-id")) : device;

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
    public static Option<string> State(string content) => new("--state") { Description = $"The owner-only directory with {content}. Keep it outside the repositories.", HelpName = "path", Required = true };

    /// <summary>Returns the serial of an option.</summary>
    /// <exception cref="InvalidOperationException">The text is not a serial.</exception>
    public static AdbSerial ToSerial(string value, string option)
    {
        var serial = AdbSerial.Create(value);
        return serial.IsSuccess ? serial.Value : throw new InvalidOperationException($"{option}: {serial.ErrorDetails.Detail}");
    }

    /// <summary>Returns the absolute path of an option.</summary>
    public static string? FullPath(string? path, string workingDirectory) => path is null ? null : Path.GetFullPath(path, workingDirectory);
}
