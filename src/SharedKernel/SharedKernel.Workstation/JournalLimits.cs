using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Checks the limits of systemd-journald and reads the ones that are in effect.</summary>
internal static partial class JournalLimits
{
    private const string SystemdAnalyze = "/usr/bin/systemd-analyze";

    /// <summary>Reports whether a setting is a known limit with a value that systemd accepts and can hold.</summary>
    public static bool IsValid(string name, string? value) => value is not null && name switch
    {
        "SystemMaxFiles" or "RuntimeMaxFiles" => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var files) && files > 0,
        "SystemMaxUse" or "SystemKeepFree" or "SystemMaxFileSize" or "RuntimeMaxUse" or "RuntimeKeepFree" or "RuntimeMaxFileSize" => IsWithin(Size().Match(value), 1),
        "MaxRetentionSec" or "MaxFileSec" => IsWithin(Duration().Match(value), 1_000_000),
        _ => false,
    };

    /// <summary>Returns the settings of all configuration files of journald, in the order in which systemd applies them.</summary>
    /// <param name="runner">Runs <c>systemd-analyze</c>, which only reads.</param>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException"><c>systemd-analyze</c> failed.</exception>
    public static async Task<Dictionary<string, string>> Effective(IProcessRunner runner, string systemRoot, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(SystemdAnalyze, $"--root={systemRoot}", "--no-pager", "cat-config", "systemd/journald.conf");
        startInfo.Environment["SYSTEMD_COLORS"] = "0";
        return Parse(await HostProgram.Output(runner, startInfo, "systemd-analyze cat-config systemd/journald.conf", cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Returns the names of the declared limits that are not in effect.</summary>
    public static string[] Differences(IReadOnlyDictionary<string, string> declared, Dictionary<string, string> effective) =>
        [.. declared.Where(limit => effective.GetValueOrDefault(limit.Key) != limit.Value).Select(static limit => limit.Key).Order(StringComparer.Ordinal)];

    /// <summary>Reads the output of <c>systemd-analyze cat-config</c>, which prints each file after a comment with its path.</summary>
    internal static Dictionary<string, string> Parse(string output)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        var isInJournal = false;
        var continued = string.Empty;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("# /", StringComparison.Ordinal))
            {
                // WHY: A section and a continued line end with their file.
                isInJournal = false;
                continued = string.Empty;
            }

            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            line = continued + line;
            if (line[^1] == '\\')
            {
                continued = line[..^1] + " ";
                continue;
            }

            continued = string.Empty;
            if (line[0] == '[')
            {
                isInJournal = line == "[Journal]";
            }
            else if (isInJournal && line.Split('=', 2, StringSplitOptions.TrimEntries) is [var name, var value])
            {
                values[name] = value;
            }
        }

        return values;
    }

    /// <summary>Reports whether the number in its unit fits the 64 bits of systemd.</summary>
    private static bool IsWithin(Match match, ulong withoutUnit)
    {
        var unit = match.Groups[2].Value switch
        {
            "K" => 1UL << 10,
            "M" => 1UL << 20,
            "G" => 1UL << 30,
            "T" => 1UL << 40,
            "s" => 1_000_000UL,
            "min" => 60_000_000UL,
            "h" => 3_600_000_000UL,
            "d" => 86_400_000_000UL,
            "w" => 604_800_000_000UL,
            _ => withoutUnit,
        };
        return match.Success
            && ulong.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number < ulong.MaxValue / unit;
    }

    [GeneratedRegex(@"\A([1-9][0-9]{0,18})([KMGT]?)\z")]
    private static partial Regex Size();

    [GeneratedRegex(@"\A([1-9][0-9]{0,18})(s|min|h|d|w)?\z")]
    private static partial Regex Duration();
}
