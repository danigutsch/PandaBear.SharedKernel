using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// Checks the programs that the person configured by a path. Whoever wrote the commits can replace a program inside the
/// repository, also when the setting itself is outside of it. A name without a directory is found through the filtered
/// <c>PATH</c>. The arguments of a program are not checked.
/// </summary>
internal static class SigningPrograms
{
    private const string Home = "~/";
    private const string CredentialSection = "credential.";
    private const string ProxyKey = "core.gitproxy";
    private const string ProxySeparator = " for ";

    private static readonly string[] PathKeys =
        ["core.askpass", "gpg.openpgp.program", "gpg.program", "gpg.ssh.program", "gpg.x509.program"];

    private static readonly string[] CommandKeys = ["core.editor", "core.sshcommand"];
    private static readonly string[] PathVariables = ["GIT_ASKPASS", "GIT_PROXY_COMMAND", "GIT_SSH", "SSH_ASKPASS"];
    private static readonly string[] CommandVariables = ["GIT_EDITOR", "GIT_SSH_COMMAND"];

    /// <summary>Refuses a program inside the repository that a setting or a variable of the person names.</summary>
    /// <param name="git">The checkout and the environment of its programs.</param>
    /// <param name="settings">The settings of the person.</param>
    /// <exception cref="InvalidOperationException">A program lies inside the repository, or its path cannot be resolved.</exception>
    public static void RequireOutside(SigningGit git, IEnumerable<SigningSetting> settings)
    {
        foreach (var setting in settings)
        {
            var isCredentialHelper = IsCredentialHelper(setting.Key);
            if (isCredentialHelper || CommandKeys.Contains(setting.Key, StringComparer.OrdinalIgnoreCase))
            {
                RequireOutside(git, isCredentialHelper ? setting.SafeKey : setting.Key, FirstWord(setting.Value));
            }
            else if (PathKeys.Contains(setting.Key, StringComparer.OrdinalIgnoreCase))
            {
                RequireOutside(git, setting.Key, setting.Value);
            }
            else if (setting.Key.Equals(ProxyKey, StringComparison.OrdinalIgnoreCase))
            {
                RequireOutside(git, setting.Key, setting.Value.Split(ProxySeparator, 2)[0]);
            }
        }

        foreach (var name in PathVariables)
        {
            RequireOutside(git, name, git.Host.FindVariable(name) ?? string.Empty);
        }

        foreach (var name in CommandVariables)
        {
            RequireOutside(git, name, FirstWord(git.Host.FindVariable(name) ?? string.Empty));
        }
    }

    private static bool IsCredentialHelper(string key) =>
        key.StartsWith(CredentialSection, StringComparison.OrdinalIgnoreCase) && key.EndsWith(".helper", StringComparison.OrdinalIgnoreCase);

    private static void RequireOutside(SigningGit git, string name, string program)
    {
        if (!program.Contains('/', StringComparison.Ordinal) && !program.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return;
        }

        var path = program.StartsWith(Home, StringComparison.Ordinal) ? Path.Join(git.Host.FindHome(), program[Home.Length..]) : program;
        if (!git.Directories.IsOutside(Path.GetFullPath(path, git.Directory)))
        {
            throw new InvalidOperationException(
                $"{name}: its program lies inside the repository, where whoever wrote the commits can replace it, or its path cannot be resolved. "
                + "Keep the program outside of the repository and name it by its full path.");
        }
    }

    /// <summary>Returns the program of a shell command without its quotes. An exclamation mark starts the command of a credential helper.</summary>
    private static string FirstWord(string command)
    {
        StringBuilder word = new();
        var quote = '\0';
        var isEscaped = false;
        foreach (var character in command.TrimStart().TrimStart('!').TrimStart())
        {
            if (isEscaped)
            {
                word.Append(character);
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
            else if (quote == '\0' && char.IsWhiteSpace(character))
            {
                break;
            }
            else
            {
                word.Append(character);
            }
        }

        return word.ToString();
    }

    /// <summary>Returns whether a character opens a quotation, or closes the open one.</summary>
    private static bool IsQuote(char character, char open) => open == '\0' ? character is '"' or '\'' : character == open;
}
