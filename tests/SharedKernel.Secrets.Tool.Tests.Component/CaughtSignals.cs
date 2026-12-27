using System.Globalization;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Reads which signals a Linux process handles. A host that ignores a signal hands that on, and then a test of the signal would prove nothing.</summary>
internal static class CaughtSignals
{
    private static readonly (string Name, int Number)[] Known = [("HUP", 1), ("INT", 2), ("QUIT", 3), ("TERM", 15)];

    /// <summary>Returns the names of the termination signals with a handler.</summary>
    public static string[] Of(int processId)
    {
        const string field = "SigCgt:";
        var line = File.ReadLines(string.Create(CultureInfo.InvariantCulture, $"/proc/{processId}/status")).First(static line => line.StartsWith(field, StringComparison.Ordinal));
        var mask = ulong.Parse(line.AsSpan(field.Length).Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return [.. Known.Where(signal => (mask >> (signal.Number - 1) & 1) == 1).Select(static signal => signal.Name)];
    }
}
