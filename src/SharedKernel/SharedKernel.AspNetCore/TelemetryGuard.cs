using System.Diagnostics;

namespace SharedKernel;

/// <summary>
/// Keeps telemetry from breaking the host or its failure handling: a failing logger, meter factory or listener is surfaced on
/// standard error (and to a debugger) with only the exception type name, and the caller continues. This source file is linked into
/// each package that uses it; each package names itself in <see cref="Source"/>.
/// </summary>
internal static partial class TelemetryGuard
{
    /// <summary>Runs a telemetry action and contains any non-fatal failure.</summary>
    /// <param name="action">The telemetry action.</param>
    public static void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is not (OutOfMemoryException or AccessViolationException))
        {
            Surface(exception.GetType().Name);
        }
    }

    /// <summary>Writes the failure to standard error and a debugger; a closed standard error is ignored because nothing is left to report to.</summary>
    private static void Surface(string exceptionType)
    {
        var line = $"{Source} telemetry failure: {exceptionType}";
        try
        {
            Console.Error.WriteLine(line);
        }
        catch (IOException)
        {
            // Standard error is closed, so there is nowhere left to report to; telemetry must not fail its caller instead.
        }

        if (Debugger.IsAttached)
        {
            Debug.Fail(line);
        }
    }
}
