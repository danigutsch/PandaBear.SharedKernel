using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>The options that every sign-in smoke command takes, and the check of the per-request deadline.</summary>
internal static class SmokeOptions
{
    /// <summary>Creates <c>--site</c>.</summary>
    internal static Option<string> Site(string description) => new("--site") { Required = true, Description = description };

    /// <summary>Creates <c>--timeout</c>, which defaults to ten seconds for each request.</summary>
    internal static Option<double> Timeout() => new NumberOption<double>("--timeout", "Deadline in seconds for each request.") { DefaultValueFactory = _ => 10 };

    /// <summary>Returns whether the deadline is finite, positive and inside the supported timer range.</summary>
    internal static bool Valid(double seconds) => double.IsFinite(seconds) && seconds > 0 && seconds <= (uint.MaxValue - 1L) / 1000d;
}
