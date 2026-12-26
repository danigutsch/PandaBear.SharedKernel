using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>Reads the answer of <c>git --version</c>.</summary>
internal static class GitVersion
{
    private const string Prefix = "git version ";

    /// <summary>
    /// Reports whether a Git reads the global configuration that it is given, and not that of the user. Git does so from version 2.32,
    /// the first one that knows <c>GIT_CONFIG_GLOBAL</c>.
    /// </summary>
    /// <param name="output">The answer, such as <c>git version 2.39.5 (Apple Git-154)</c>.</param>
    /// <returns><see langword="false"/> also when the answer has no version.</returns>
    public static bool ReadsGivenConfiguration(string output) =>
        output.StartsWith(Prefix, StringComparison.Ordinal)
        && output[Prefix.Length..].Split('.') is [var first, var second, ..]
        && int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
        && int.TryParse(second.TrimEnd('\r', '\n'), NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
        && (major > 2 || (major == 2 && minor >= 32));
}
