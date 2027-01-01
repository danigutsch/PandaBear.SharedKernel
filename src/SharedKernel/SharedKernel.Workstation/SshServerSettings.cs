using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Looks for ways to log in that the entries of <c>authorized_keys</c> do not show.</summary>
[SupportedOSPlatform("linux")]
internal static partial class SshServerSettings
{
    private const string Main = "etc/ssh/sshd_config";
    private const string DropIns = "etc/ssh/sshd_config.d";

    private static readonly HashSet<string> KnownFiles = new(StringComparer.Ordinal)
    {
        "none", ".ssh/authorized_keys", "%h/.ssh/authorized_keys", ".ssh/authorized_keys2", "%h/.ssh/authorized_keys2",
    };

    /// <summary>
    /// Returns the name of the first setting that can let an account in through another file, a command, or a certificate authority, or that
    /// includes a file from elsewhere, or <see langword="null"/>.
    /// </summary>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="hardening">The settings that the listener installs.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="UnauthorizedAccessException">The account cannot read a settings file.</exception>
    /// <exception cref="IOException">A settings file cannot be read.</exception>
    public static async Task<string?> OtherLogin(string systemRoot, string hardening, CancellationToken ct)
    {
        var directory = Path.Join(systemRoot, DropIns);
        var main = Path.Join(systemRoot, Main);
        string[] files = [.. Directory.Exists(directory) ? Directory.GetFiles(directory, "*.conf") : [], .. File.Exists(main) ? [main] : Array.Empty<string>()];
        List<string> settings = [hardening];
        foreach (var file in files)
        {
            settings.Add(await BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit, ct).ConfigureAwait(false));
        }

        return settings
            .SelectMany(static text => text.Split('\n'))
            .Select(static line => Setting.Match(line))
            .Where(static match => match.Success && IsOther(match.Groups["name"].Value, Words(match.Groups["value"].Value)))
            .Select(static match => match.Groups["name"].Value)
            .FirstOrDefault();
    }

    private static string[] Words(string value) =>
        value.Split('#')[0].Split((char[])[' ', '\t', '\r', '"'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsOther(string name, string[] values) => name.ToUpperInvariant() switch
    {
        "AUTHORIZEDKEYSFILE" => values.Any(static value => !KnownFiles.Contains(value)),
        "INCLUDE" => values.Any(static value => value is not ("/etc/ssh/sshd_config.d/*.conf" or "sshd_config.d/*.conf")),
        _ => values is not ["none"],
    };

    [GeneratedRegex(
        """^\s*(?<name>AuthorizedKeysFile|AuthorizedKeysCommand|TrustedUserCAKeys|Include)[\s="]+(?<value>.*)$""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Setting { get; }
}
