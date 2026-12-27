using System.Text.RegularExpressions;

namespace SharedKernel.Secrets;

/// <summary>Describes a failed encryption without the text of sops: a parse error can quote the content.</summary>
internal static partial class EncryptionFailure
{
    /// <summary>Returns a message with the exit code when the detail holds one.</summary>
    public static string Describe(string? detail)
    {
        var exitCode = ExitCode().Match(detail ?? string.Empty).Groups["code"].Value;
        return $"sops could not encrypt the content{(exitCode.Length > 0 ? $" (exit code {exitCode})" : string.Empty)}; nothing was written.";
    }

    [GeneratedRegex("^sops exited with code (?<code>-?[0-9]{1,10}):", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExitCode();
}
