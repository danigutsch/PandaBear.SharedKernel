using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one command that prints a JSON report, together with what its transcript must not contain.</summary>
/// <param name="exit">The exit code.</param>
/// <param name="report">The parsed report, or <see langword="null"/> when none was printed.</param>
/// <param name="error">The text that the test reads as error output.</param>
/// <param name="screening">What was visible to a reader and what must not appear in it.</param>
internal sealed class ScreenedReport(int exit, JsonObject? report, string error, Screening screening)
{
    /// <summary>Gets the exit code.</summary>
    public int Exit { get; } = exit;

    /// <summary>Gets the parsed report, or <see langword="null"/> when none was printed.</summary>
    public JsonObject? Report { get; } = report;

    /// <summary>Gets the error output.</summary>
    public string Error { get; } = error;

    /// <summary>Splits the outcome into its exit code, report and error output.</summary>
    /// <param name="exit">The exit code.</param>
    /// <param name="report">The report.</param>
    /// <param name="error">The error output.</param>
    public void Deconstruct(out int exit, out JsonObject? report, out string error)
    {
        exit = Exit;
        report = Report;
        error = Error;
    }

    /// <summary>Asserts that no secret, token or private path reached what the command printed.</summary>
    public void ShouldNotLeakSecrets() => screening.ShouldHoldNoSecret();
}
