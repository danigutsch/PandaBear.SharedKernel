using System.Buffers;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// Checks the programs that the person configured. Whoever wrote the commits can replace a program inside the repository, also
/// when the setting itself is outside of it. A name without a directory is looked up in the filtered <c>PATH</c>, and a name
/// that is not there is accepted. A shell command is not interpreted: only the program that it starts with is checked, after
/// assignments, and what a launcher such as <c>env</c> or <c>sh</c> starts.
/// </summary>
internal static class SigningPrograms
{
    private const string Home = "~/";
    private const string Here = "./";
    private const string GpgSection = "gpg.";
    private const string CredentialSection = "credential.";
    private const string CredentialProgram = "git-credential-";
    private const string HookSection = "hook.";
    private const string AskPassKey = "core.askpass";
    private const string ProxyKey = "core.gitproxy";
    private const string ProxySeparator = " for ";

    private static readonly string[] GpgKeys = ["gpg.openpgp.program", "gpg.program", "gpg.ssh.program", "gpg.x509.program"];
    private static readonly string[] CommandKeys = ["core.editor", "core.sshcommand"];
    private static readonly string[] PathVariables = ["GIT_ASKPASS", "GIT_PROXY_COMMAND", "GIT_SSH", "SSH_ASKPASS"];
    private static readonly string[] CommandVariables = ["GIT_EDITOR", "GIT_SSH_COMMAND"];
    private static readonly string[] Launchers = ["command", "env", "exec", "nohup"];
    private static readonly string[] Shells = ["bash", "dash", "sh", "zsh"];
    private static readonly SearchValues<char> NameCharacters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz0123456789");

    /// <summary>Refuses a program inside the repository that a setting or a variable of the person names.</summary>
    /// <param name="git">The checkout and the environment of its programs.</param>
    /// <param name="settings">The settings of the person.</param>
    /// <exception cref="InvalidOperationException">A program lies inside the repository, or its path cannot be resolved.</exception>
    public static void RequireOutside(SigningGit git, IEnumerable<SigningSetting> settings)
    {
        foreach (var setting in settings)
        {
            var name = setting.Key.StartsWith(GpgSection, StringComparison.OrdinalIgnoreCase) ? setting.Key : setting.SafeKey;
            RequireOutside(git, name, FindPrograms(git, setting.Key, setting.Value));
        }

        foreach (var name in PathVariables)
        {
            RequireOutside(git, name, [git.Host.FindVariable(name) ?? string.Empty]);
        }

        foreach (var name in CommandVariables)
        {
            RequireOutside(git, name, FindPrograms(git, ReadWords(git.Host.FindVariable(name) ?? string.Empty)));
        }
    }

    /// <summary>Returns the programs that a setting names, or none when it names no program.</summary>
    private static IEnumerable<string> FindPrograms(SigningGit git, string key, string value)
    {
        if (CommandKeys.Contains(key, StringComparer.OrdinalIgnoreCase) || IsNamed(key, HookSection, ".command"))
        {
            return FindPrograms(git, ReadWords(value));
        }

        if (IsNamed(key, CredentialSection, ".helper"))
        {
            return value.StartsWith('!', StringComparison.Ordinal) || Path.IsPathRooted(value)
                ? FindPrograms(git, ReadWords(value))
                : ReadWords(CredentialProgram + value).Take(1);
        }

        if (GpgKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            return FindGpgPrograms(git, value);
        }

        return key.Equals(AskPassKey, StringComparison.OrdinalIgnoreCase) ? [value]
            : key.Equals(ProxyKey, StringComparison.OrdinalIgnoreCase) ? [value.Split(ProxySeparator, 2)[0]]
            : [];
    }

    /// <summary>
    /// Returns the program in the home directory for a value that starts with <c>~/</c>. Git before 2.51 reads such a value as a
    /// path in the checkout, so a program that exists there counts as well.
    /// </summary>
    private static IEnumerable<string> FindGpgPrograms(SigningGit git, string value) =>
        File.Exists(Path.Join(git.Directory, value)) ? [value, ExpandHome(git, value)] : [ExpandHome(git, value)];

    /// <summary>Returns the program of a shell command and, while that is a launcher, the one that it starts.</summary>
    private static IEnumerable<string> FindPrograms(SigningGit git, IEnumerable<string> words)
    {
        var rest = SkipAssignments(words);
        while (rest is [var program, ..])
        {
            yield return ExpandHome(git, program);
            rest = FindStarted(Path.GetFileName(program), rest[1..]);
        }
    }

    /// <summary>
    /// Returns what a launcher starts, with its arguments. A shell looks for a script in the current directory first, and the
    /// text after its option <c>-c</c> is not a program.
    /// </summary>
    private static string[] FindStarted(string launcher, string[] arguments)
    {
        var isShell = Shells.Contains(launcher, StringComparer.Ordinal);
        if (!isShell && !Launchers.Contains(launcher, StringComparer.Ordinal))
        {
            return [];
        }

        var options = arguments.TakeWhile(static word => IsOption(word) || IsAssignment(word)).ToArray();
        var started = arguments[options.Length..];
        return !isShell ? started
            : Array.Exists(options, static word => !word.StartsWith("--", StringComparison.Ordinal) && IsOption(word) && word.Contains('c', StringComparison.Ordinal)) ? []
            : started is [var script, .. var rest] && !HasDirectory(script) ? [Here + script, .. rest]
            : started;
    }

    private static string[] SkipAssignments(IEnumerable<string> words) => [.. words.SkipWhile(IsAssignment)];

    private static bool IsOption(string word) => word.StartsWith('-', StringComparison.Ordinal);

    private static bool IsAssignment(string word) =>
        word.IndexOf('=', StringComparison.Ordinal) is > 0 and var end
        && !char.IsAsciiDigit(word[0]) && word.AsSpan(0, end).IndexOfAnyExcept(NameCharacters) < 0;

    private static bool IsNamed(string key, string section, string name) =>
        key.StartsWith(section, StringComparison.OrdinalIgnoreCase) && key.EndsWith(name, StringComparison.OrdinalIgnoreCase);

    private static bool HasDirectory(string program) =>
        program.Contains('/', StringComparison.Ordinal) || program.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static string ExpandHome(SigningGit git, string program) =>
        program.StartsWith(Home, StringComparison.Ordinal) ? Path.Join(git.Host.FindHome(), program[Home.Length..]) : program;

    private static void RequireOutside(SigningGit git, string name, IEnumerable<string> programs)
    {
        foreach (var program in programs.Where(static program => !string.IsNullOrWhiteSpace(program)))
        {
            var path = HasDirectory(program) ? program : git.Host.FindProgram(program);
            if (path is not null && !git.Directories.IsOutside(Path.GetFullPath(path, git.Directory)))
            {
                throw new InvalidOperationException(
                    $"{name}: its program lies inside the repository, where whoever wrote the commits can replace it, or its path cannot be resolved. "
                    + "Keep the program outside of the repository, also when a link leads to it, and name it by its full path.");
            }
        }
    }

    /// <summary>
    /// Returns the words of a shell command without their quotes. An exclamation mark starts the command of a credential
    /// helper. A quoted tilde does not stand for the home directory, so its word starts with the current directory.
    /// </summary>
    private static List<string> ReadWords(string command)
    {
        List<string> words = [];
        StringBuilder word = new();
        var quote = '\0';
        var isEscaped = false;
        foreach (var character in command.TrimStart().TrimStart('!'))
        {
            if (isEscaped)
            {
                AppendQuoted(word, character);
                isEscaped = false;
            }
            else if (character == '\\' && quote != '\'')
            {
                isEscaped = true;
            }
            else if (IsQuote(character, quote))
            {
                quote = quote == '\0' ? character : '\0';
            }
            else if (quote != '\0')
            {
                AppendQuoted(word, character);
            }
            else if (char.IsWhiteSpace(character))
            {
                EndWord(words, word);
            }
            else
            {
                word.Append(character);
            }
        }

        EndWord(words, word);
        return words;
    }

    private static void AppendQuoted(StringBuilder word, char character) =>
        word.Append(word.Length == 0 && character == '~' ? Here : string.Empty).Append(character);

    private static void EndWord(List<string> words, StringBuilder word)
    {
        if (word.Length > 0)
        {
            words.Add(word.ToString());
            word.Clear();
        }
    }

    /// <summary>Returns whether a character opens a quotation, or closes the open one.</summary>
    private static bool IsQuote(char character, char open) => open == '\0' ? character is '"' or '\'' : character == open;
}
