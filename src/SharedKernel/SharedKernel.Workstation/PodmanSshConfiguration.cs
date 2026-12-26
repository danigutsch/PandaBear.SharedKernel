using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Checks that the SSH configuration does not send Podman to another server than the declared one. It reads the configuration of the
/// account and of the system with their included files, and never changes one.
/// </summary>
/// <remarks>
/// Podman reads both files for every connection that is not of a Podman machine, with the host of the address as the alias. A
/// <c>HostName</c> replaces that host before the key is looked up, so the pin of the declared host would say nothing. <c>User</c>,
/// <c>Port</c>, and <c>IdentityFile</c> count only when the connection has none, and the declared one has all three. Podman reads no key
/// that names a file of known hosts. See <c>sshClient</c> in
/// https://github.com/containers/podman/blob/v5.6.0/pkg/bindings/connection.go and
/// https://github.com/containers/podman/blob/v5.7.0/pkg/bindings/connection.go, which also always takes the SSH client that is built into
/// Podman. Its parser is https://github.com/kevinburke/ssh_config/blob/v1.4.0/config.go. That one drops a file with <c>Match</c>, and
/// later versions read some of these blocks, so here each one counts for every host.
/// </remarks>
internal sealed class PodmanSshConfiguration
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 5;
    private const int MaxFiles = 256;

    // WHY: A backslash separates directories only on Windows. Elsewhere it changes the meaning of a pattern.
    private static readonly string Unsupported = OperatingSystem.IsWindows() ? "\"[%$" : "\"[%$\\";

    private readonly string _home;
    private readonly string _host;
    private int _files;

    private PodmanSshConfiguration(string home, string host)
    {
        _home = home;
        _host = host;
    }

    /// <summary>Checks that no file sets another host name for a host.</summary>
    /// <param name="home">The home directory of the account.</param>
    /// <param name="systemFile">The absolute path of the configuration of the system.</param>
    /// <param name="host">The declared host.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The account may not read a file.</exception>
    /// <exception cref="InvalidOperationException">A file sets another host name, or has an <c>Include</c> that cannot be followed.</exception>
    public static async Task RequireSameHost(string home, string systemFile, string host, CancellationToken cancellationToken)
    {
        PodmanSshConfiguration configuration = new(home, host);
        await configuration.Check(Path.Join(home, ".ssh", "config"), Path.Join(home, ".ssh"), 0, cancellationToken).ConfigureAwait(false);
        await configuration.Check(systemFile, Path.GetDirectoryName(systemFile)!, 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task Check(string file, string directory, int depth, CancellationToken cancellationToken)
    {
        if (!File.Exists(file))
        {
            return;
        }

        if (depth > MaxDepth || ++_files > MaxFiles)
        {
            throw new InvalidOperationException($"The SSH configuration includes too many files, the last one {file}, so the server of Podman is not known.");
        }

        var content = await BoundedReader.ReadFile(file, MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"{file} is larger than 1 MiB.");
        foreach (var include in Includes(file, Encoding.UTF8.GetString(content)))
        {
            foreach (var included in Files(file, directory, include))
            {
                await Check(included, directory, depth + 1, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Returns the patterns of the included files that count for the host.</summary>
    /// <exception cref="InvalidOperationException">The file sets another host name for the host.</exception>
    private List<string> Includes(string file, string text)
    {
        List<string> includes = [];
        var counts = true;
        foreach (var line in text.Split('\n'))
        {
            var (key, value) = Setting(line);
            switch (key.ToUpperInvariant())
            {
                case "HOST":
                    counts = CanMatch(value);
                    break;
                case "MATCH":
                    counts = true;
                    break;
                case "HOSTNAME" when counts && value != _host:
                    throw new InvalidOperationException(
                        $"{file} sets a HostName that can count for {_host}, and Podman would connect to that name without its pinned key. Declare the real name as host, or exclude the host there with !{_host}.");
                case "INCLUDE" when counts:
                    includes.AddRange(Words(value));
                    break;
                default:
                    break;
            }
        }

        return includes;
    }

    // WHY: The parser of Podman ends a value at the first #, wherever it stands.
    private static (string Key, string Value) Setting(string line)
    {
        var text = line.Split('#', 2)[0].Trim(' ', '\t', '\r');
        var end = text.AsSpan().IndexOfAny(" \t\r=");
        if (end < 0)
        {
            return (text, string.Empty);
        }

        var value = text[end..].TrimStart(' ', '\t');
        return (text[..end], (value.StartsWith('=', StringComparison.Ordinal) ? value[1..] : value).Trim());
    }

    private static string[] Words(string value) => value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Reports whether a <c>Host</c> line can match the host. Only an exclusion of exactly this host counts, because a program that reads
    /// other patterns differently would otherwise still connect.
    /// </summary>
    private bool CanMatch(string patterns) =>
        !patterns.Split(' ').Contains($"!{_host}", StringComparer.Ordinal) && Words(patterns).Any(pattern => IsMatch(pattern.Trim('"')));

    // WHY: In the parser of Podman a ? also stands for no character.
    private bool IsMatch(string pattern) => Regex.IsMatch(
        _host,
        $"^{Regex.Escape(pattern).Replace(@"\*", ".*", StringComparison.Ordinal).Replace(@"\?", ".?", StringComparison.Ordinal)}$",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Returns the files that an <c>Include</c> names, which can have <c>*</c> and <c>?</c> in the name of the file.</summary>
    private string[] Files(string file, string directory, string include)
    {
        var isBelowHome = include.StartsWith("~/", StringComparison.Ordinal);
        var name = Path.GetFileName(include);
        if (include.AsSpan().IndexOfAny(Unsupported) >= 0
            || include[..^name.Length].AsSpan().IndexOfAny('*', '?') >= 0
            || (include[0] == '~' && !isBelowHome))
        {
            throw new InvalidOperationException(
                $"{file} has an Include that cannot be followed, so the server of Podman is not known. Name the file without quotes, variables, and patterns in a directory.");
        }

        var path = isBelowHome ? Path.Join(_home, include[2..]) : Path.Combine(directory, include);
        if (name.AsSpan().IndexOfAny('*', '?') < 0)
        {
            return [path];
        }

        var parent = Path.GetDirectoryName(path)!;
        return Directory.Exists(parent)
            ? Directory.GetFileSystemEntries(parent, name, new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })
            : [];
    }
}
