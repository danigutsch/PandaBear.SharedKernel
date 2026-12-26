using System.Globalization;

namespace SharedKernel.Android;

/// <summary>Reads the output of <c>dumpsys package</c>.</summary>
internal static class PackageDump
{
    private const string EnabledPrefix = "enabled=";
    private const int MaxMode = 4;

    /// <summary>Returns the <c>enabled=</c> value of a package for a user, from the <c>Packages:</c> section only. The section of replaced system packages holds old values.</summary>
    /// <exception cref="InvalidOperationException">The value is missing, repeated or not from 0 to 4, or the package is not installed.</exception>
    public static int ReadMode(string dump, string package, string user)
    {
        var fields = Lines(dump, package).Where(line => line.StartsWith($"User {user}: ", StringComparison.Ordinal))
            .Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToArray();
        return fields is [var state]
            && state.Contains("installed=true", StringComparer.Ordinal)
            && state.Where(static field => field.StartsWith(EnabledPrefix, StringComparison.Ordinal)).ToArray() is [var enabled]
            && int.TryParse(enabled.AsSpan(EnabledPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var mode)
            && mode <= MaxMode
                ? mode
                : throw new InvalidOperationException("The phone does not report the state of the package.");
    }

    /// <summary>Returns the trimmed lines of one package in the <c>Packages:</c> section.</summary>
    private static IEnumerable<string> Lines(string dump, string package)
    {
        var inSection = false;
        var inPackage = false;
        foreach (var line in dump.Split('\n').Select(static line => line.TrimEnd()).Where(static line => line.Length > 0))
        {
            var text = line.TrimStart();
            if (text.Length == line.Length)
            {
                inSection = line == "Packages:";
                inPackage = false;
            }
            else if (text.StartsWith("Package [", StringComparison.Ordinal))
            {
                inPackage = inSection && text.StartsWith($"Package [{package}] (", StringComparison.Ordinal);
            }
            else if (inPackage)
            {
                yield return text;
            }
        }
    }
}
