using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads what the native Home Assistant validators said. Output that confirms neither acceptance nor rejection proves nothing.</summary>
internal static class HomeAssistantValidators
{
    /// <summary>The native HTTP schema rejection marker.</summary>
    internal const string HttpRejected = "Home Assistant HTTP storage schema rejected the input";

    /// <summary>The native HTTP schema acceptance marker.</summary>
    internal const string HttpAccepted = "Home Assistant HTTP storage schema accepted the input";

    /// <summary>Gets the verdict for a validator that gave no usable answer.</summary>
    internal static SmokeVerdict Unavailable { get; } = SmokeVerdict.Unproven("validator unavailable");

    /// <summary>Reads the real check_config diagnostic, including schema failures with exit code zero.</summary>
    internal static SmokeVerdict Configuration(CapturedProcessOutput result)
    {
        var output = Encoding.UTF8.GetString(result.StandardOutput.Span) + "\n" + result.StandardError;
        if (result.ExitCode != 0 || !output.Contains("Testing configuration at /config", StringComparison.Ordinal))
        {
            return Unavailable;
        }

        return output.Contains("Incorrect config", StringComparison.Ordinal) || output.Contains("Invalid config", StringComparison.Ordinal) ? Rejected() : Accepted();
    }

    /// <summary>Accepts only the adapter's own schema outcome on its designated output stream and exit code.</summary>
    internal static SmokeVerdict Http(CapturedProcessOutput result) => result.ExitCode switch
    {
        0 when Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n') == HttpAccepted => Accepted(),
        1 when result.StandardError.Split('\n').Any(static line => line.TrimEnd('\r') == HttpRejected) => Rejected(),
        _ => Unavailable
    };

    private static SmokeVerdict Accepted() => SmokeVerdict.Pass("accepted");

    private static SmokeVerdict Rejected() => SmokeVerdict.Fail("rejected");
}
