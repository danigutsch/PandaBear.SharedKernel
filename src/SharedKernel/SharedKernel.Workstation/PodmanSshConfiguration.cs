using System.Globalization;
using System.IO.Enumeration;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Checks that the SSH configuration does not send Podman to another server than the declared one. It reads the configuration of the
/// account and of the system with their included files, and never changes one. A text that Podman could read in another way is refused.
/// </summary>
/// <remarks>
/// Podman reads both files for every connection that is not of a Podman machine, with the host of the address as the alias. A
/// <c>HostName</c> replaces that host before the key is looked up, so the pin of the declared host would say nothing. <c>User</c>,
/// <c>Port</c>, and <c>IdentityFile</c> count only when the connection has none, and the declared one has all three. Podman reads no key
/// that names a file of known hosts. See <c>sshClient</c> in
/// https://github.com/containers/podman/blob/v5.6.0/pkg/bindings/connection.go and
/// https://github.com/containers/podman/blob/v5.7.0/pkg/bindings/connection.go, which also always takes the SSH client that is built into
/// Podman. Its parser is lexer.go, parser.go, and config.go of https://github.com/kevinburke/ssh_config/tree/v1.2.0 and
/// https://github.com/kevinburke/ssh_config/tree/v1.4.0, which read a text alike. That one drops a file with <c>Match</c>, and later
/// versions read some of these blocks, so here each one counts for every host.
/// </remarks>
internal sealed class PodmanSshConfiguration
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 5;
    private const int MaxFiles = 256;

    private readonly string _accountDirectory;
    private readonly string _systemDirectory;
    private readonly string _host;
    private int _files;

    private PodmanSshConfiguration(string accountDirectory, string systemDirectory, string host)
    {
        _accountDirectory = accountDirectory;
        _systemDirectory = systemDirectory;
        _host = host;
    }

    /// <summary>Checks that no file sets another host name for a host.</summary>
    /// <param name="home">The home directory of the account.</param>
    /// <param name="systemFile">The absolute path of the configuration of the system.</param>
    /// <param name="host">The declared host.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The account may not read a file.</exception>
    /// <exception cref="InvalidOperationException">A file sets another host name, or has a text or an <c>Include</c> whose meaning is not certain.</exception>
    public static async Task RequireSameHost(string home, string systemFile, string host, CancellationToken cancellationToken)
    {
        var accountDirectory = Path.Join(home, ".ssh");
        PodmanSshConfiguration configuration = new(accountDirectory, Path.GetDirectoryName(systemFile)!, host);
        await configuration.Check(Path.Join(accountDirectory, "config"), 0, cancellationToken).ConfigureAwait(false);
        await configuration.Check(systemFile, 0, cancellationToken).ConfigureAwait(false);
    }

    private async Task Check(string file, int depth, CancellationToken cancellationToken)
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
            foreach (var included in Files(file, include))
            {
                await Check(included, depth + 1, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Returns the patterns of the included files that count for the host.</summary>
    /// <exception cref="InvalidOperationException">The file sets another host name for the host, or a line can be read in two ways.</exception>
    private List<string> Includes(string file, string text)
    {
        List<string> includes = [];
        var counts = true;
        var number = 0;
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            number++;
            var (key, value) = Setting(line) ?? throw Unclear(file, number);
            switch (key.ToUpperInvariant())
            {
                case "HOST":
                    counts = CanMatch(IsPlain(value) ? value : throw Unclear(file, number));
                    break;
                case "MATCH":
                    counts = true;
                    break;
                case "HOSTNAME" when counts && !IsDeclaredHost(value):
                    throw new InvalidOperationException(
                        $"{file} sets a HostName that can count for {_host}, and Podman would connect to that name without its pinned key. Declare the real name as host, or exclude the host there with !{_host}.");
                case "INCLUDE" when counts:
                    includes.AddRange((IsPlain(value) ? value : throw Unclear(file, number)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
                    break;
                default:
                    break;
            }
        }

        return includes;
    }

    private static InvalidOperationException Unclear(string file, int number) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"{file} line {number} could be read by Podman in another way, so its server is not known. Use only ASCII characters there, and spaces between the words."));

    /// <summary>
    /// Returns the key and the value of a line, which are empty for a comment, or <see langword="null"/> for a line with a carriage return
    /// that does not end it, or with a key outside ASCII.
    /// </summary>
    /// <remarks>
    /// The parser of Podman skips a carriage return before a key, ends a key at one, and keeps one in a value. It compares keys in lower case
    /// by the rules of Unicode, where İ becomes i. It ends a value at the first #, but a # in a key is a part of it.
    /// </remarks>
    private static (string Key, string Value)? Setting(string line)
    {
        var text = line.TrimStart(' ', '\t');
        if (line.Contains('\r', StringComparison.Ordinal))
        {
            return null;
        }

        if (text.StartsWith('#', StringComparison.Ordinal))
        {
            return (string.Empty, string.Empty);
        }

        var end = text.AsSpan().IndexOfAny(" \t=");
        var key = end < 0 ? text : text[..end];
        var value = text[key.Length..].TrimStart(' ', '\t');
        value = value.StartsWith('=', StringComparison.Ordinal) ? value[1..].TrimStart(' ', '\t') : value;
        return Ascii.IsValid(key) ? (key, value.Split('#', 2)[0]) : null;
    }

    // WHY: The parser of Podman separates words only at spaces, so every other white space is a part of a word.
    private static bool IsPlain(string value) => value.All(static character => character is >= ' ' and <= '~');

    // WHY: Podman puts the value into an address without brackets, so an IPv6 address would lose its last part to the port.
    private bool IsDeclaredHost(string value) => value.TrimEnd(' ', '\t') == _host && !_host.Contains(':', StringComparison.Ordinal);

    /// <summary>
    /// Reports whether a <c>Host</c> line can match the host. Only an exclusion of exactly this host counts. A <c>?</c> also stands for no
    /// character in the parser of Podman, so it is taken for a <c>*</c>.
    /// </summary>
    private bool CanMatch(string patterns)
    {
        var words = patterns.Split(' ');
        return !words.Contains($"!{_host}", StringComparer.Ordinal)
            && words.Any(word => FileSystemName.MatchesSimpleExpression(word.Trim('"').Replace('?', '*'), _host));
    }

    /// <summary>
    /// Returns the files that an <c>Include</c> names, which can have <c>*</c> and <c>?</c> in the name of the file. As in the parser of Podman, a
    /// relative one starts at the directory of the system in every file whose path starts with that directory, and otherwise at the one of
    /// the account. On Windows that parser does not recognize the directory of the system.
    /// </summary>
    private string[] Files(string file, string include)
    {
        var isOfSystem = !OperatingSystem.IsWindows() && Path.GetFullPath(file).StartsWith(_systemDirectory, StringComparison.Ordinal);
        var path = Path.Combine(isOfSystem ? _systemDirectory : _accountDirectory, include);
        var name = Path.GetFileName(path);
        var parent = path[..^name.Length];
        if (!CanFollow(include) || parent.AsSpan().IndexOfAny(DirectoryPatterns) >= 0)
        {
            throw NotFollowed(file);
        }

        if (name.AsSpan().IndexOfAny('*', '?') < 0)
        {
            return [path];
        }

        if (!Directory.Exists(parent))
        {
            return [];
        }

        // WHY: A ? of Podman stands for a whole character, and one of .NET for a UTF-16 unit.
        var files = Directory.GetFileSystemEntries(parent, name.Replace('?', '*'), new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });
        return files.All(File.Exists) ? files : throw NotFollowed(file);
    }

    // WHY: A backslash separates directories on Windows. Elsewhere it changes the meaning of the next character in a pattern.
    private static string DirectoryPatterns => OperatingSystem.IsWindows() ? "*?[" : "*?[\\";

    /// <summary>
    /// Reports whether an <c>Include</c> means the same file for every program. Podman takes <c>~</c> as the name of a directory, and a
    /// path of Windows without a drive as a relative one.
    /// </summary>
    private static bool CanFollow(string include) =>
        include.AsSpan().IndexOfAny(OperatingSystem.IsWindows() ? "\"[%$" : "\"[%$\\") < 0
        && include[0] != '~'
        && !include.Split('/', '\\').Contains("..", StringComparer.Ordinal)
        && Path.IsPathRooted(include) == Path.IsPathFullyQualified(include);

    private static InvalidOperationException NotFollowed(string file) => new(
        $"{file} has an Include that cannot be followed, so the server of Podman is not known. Name files that exist, with an absolute path or one below the directory of the configuration, and without quotes, variables, ~, .., and patterns in a directory.");
}
