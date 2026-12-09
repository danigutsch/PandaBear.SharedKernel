using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>The options that every sign-in smoke command takes, and the check of the per-request deadline.</summary>
internal static class SmokeOptions
{
    /// <summary>Creates <c>--site</c>.</summary>
    internal static Option<string> Site(string description) => new("--site") { Required = true, Description = description };

    /// <summary>Creates <c>--timeout</c>, which defaults to the ten seconds of the scripts it replaces.</summary>
    internal static Option<double> Timeout() => new("--timeout") { DefaultValueFactory = _ => 10, Description = "Deadline in seconds for each request." };

    /// <summary>Returns whether the deadline is finite, positive and inside the supported timer range.</summary>
    internal static bool Valid(double seconds) => double.IsFinite(seconds) && seconds > 0 && seconds <= (uint.MaxValue - 1L) / 1000d;
}
