using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Separates an observed native acceptance or rejection from an unavailable validator.</summary>
/// <param name="ExitCode">The propagated process or validation failure code.</param>
/// <param name="Rejected">Whether the native schema rejected the input.</param>
/// <param name="Accepted">Whether the native validator confirmed acceptance.</param>
internal sealed record HomeAssistantVerdict(int ExitCode, bool Rejected, bool Accepted)
{
    /// <summary>The native HTTP schema rejection marker.</summary>
    internal const string HttpRejected = "Home Assistant HTTP storage schema rejected the input";
    /// <summary>The native HTTP schema acceptance marker.</summary>
    internal const string HttpAccepted = "Home Assistant HTTP storage schema accepted the input";

    /// <summary>Reads the real check_config diagnostic, including schema failures with exit code zero.</summary>
    internal static HomeAssistantVerdict Configuration(CapturedProcessOutput result)
    {
        var output = Encoding.UTF8.GetString(result.StandardOutput.Span) + "\n" + result.StandardError;
        var ran = result.ExitCode == 0 && output.Contains("Testing configuration at /config", StringComparison.Ordinal);
        var rejected = output.Contains("Incorrect config", StringComparison.Ordinal) || output.Contains("Invalid config", StringComparison.Ordinal);
        return From(result.ExitCode, ran && rejected, ran && !rejected);
    }

    /// <summary>Accepts only the adapter's own schema outcome on its designated output stream and exit code.</summary>
    internal static HomeAssistantVerdict Http(CapturedProcessOutput result)
    {
        var rejected = result.ExitCode == 1 && result.StandardError.Split('\n').Any(line => line.TrimEnd('\r') == HttpRejected);
        var accepted = result.ExitCode == 0 && Encoding.UTF8.GetString(result.StandardOutput.Span).TrimEnd('\r', '\n') == HttpAccepted;
        return From(result.ExitCode, rejected, accepted);
    }

    private static HomeAssistantVerdict From(int exit, bool rejected, bool accepted) => new(accepted ? 0 : exit == 0 ? 1 : exit, rejected, accepted);
}
