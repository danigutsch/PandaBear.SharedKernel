namespace SharedKernel.Workstation;

/// <summary>
/// Reads the arguments of the GitHub CLI as far as the bridge needs them: whether they are an <c>auth</c> command, and whether they name
/// another host, which must not get the token of the declared one by mistake. It does not know every option of the GitHub CLI, so it refuses
/// each argument that could name a host in a way that depends on an option that it does not know.
/// </summary>
/// <param name="host">The declared host.</param>
internal sealed class GitHubCliArguments(string host)
{
    private const string InsecureStorage = "--insecure-storage";
    private const string Repository = "--repo";
    private const string HostName = "--hostname";

    /// <summary>Options whose value is only text, in every command that has them.</summary>
    private static readonly HashSet<string> TextOptions = new(StringComparer.Ordinal)
    {
        "--title", "--body", "--notes", "--subject", "--description", "--jq", "--field", "--raw-field", "--header", "--head", "--label",
        "--add-label", "--remove-label", "--search",
    };

    /// <summary>Options that take no separate value, in every command that has them, so they never consume the next argument.</summary>
    private static readonly HashSet<string> Switches = new(StringComparer.Ordinal)
    {
        "--draft", "--fill", "--web", "--squash", "--merge", "--rebase", "--approve", "--request-changes", "--prerelease",
        "--generate-notes", "--silent", "--paginate", "--include", "--auto", "--delete-branch",
    };

    private readonly GitHubTargets _targets = new(host);

    /// <summary>Reports whether the arguments are an <c>auth</c> command.</summary>
    /// <exception cref="InvalidOperationException">The bridge refuses the arguments.</exception>
    public bool IsAuthentication(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return false;
        }

        var command = arguments[0];
        CheckCommand(command, arguments);
        var isAfterSeparator = false;
        for (var index = 1; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            isAfterSeparator |= argument == "--";
            if (isAfterSeparator && command == "search")
            {
                break;
            }

            if (argument is Repository or "-R" or HostName || (argument == "-h" && command == "auth"))
            {
                index++;
                CheckTarget(argument, index < arguments.Count ? arguments[index] : throw new InvalidOperationException($"{argument} needs a value."));
            }
            else if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                CheckLongOption(command, argument, isAfterSeparator);
            }
            else if (argument.Length > 1 && argument[0] == '-')
            {
                CheckShortOptions(command, argument, isAfterSeparator);
            }
            else if (isAfterSeparator || !IsTextValue(command, arguments, index))
            {
                CheckWord(command, argument);
            }
        }

        return command == "auth";
    }

    private static void CheckCommand(string command, IReadOnlyList<string> arguments)
    {
        if (command.StartsWith('-', StringComparison.Ordinal) && (arguments.Count > 1 || command is not ("--version" or "--help" or "-h")))
        {
            throw new InvalidOperationException("The arguments of the GitHub CLI must start with its command.");
        }

        if (command == "alias" || (command == "auth" && arguments.Contains("setup-git")))
        {
            throw new InvalidOperationException("The bridge refuses gh alias and gh auth setup-git, because they change files of only one of the two installations.");
        }

        if (command == "auth" && arguments.Contains("status") && arguments.Any(ShowsToken) && !arguments.Any(NamesHost))
        {
            throw new InvalidOperationException("The bridge refuses gh auth status --show-token without --hostname, because it prints the tokens of every host.");
        }
    }

    private static bool ShowsToken(string argument) =>
        argument == "--show-token"
        || argument.StartsWith("--show-token=", StringComparison.Ordinal)
        || (argument.Length > 1 && argument[0] == '-' && argument[1] is not ('-' or 'q') && argument.Contains('t', StringComparison.Ordinal));

    // WHY: The host itself is checked with the other arguments.
    private static bool NamesHost(string argument) =>
        argument == HostName
        || argument.StartsWith(HostName + "=", StringComparison.Ordinal)
        || argument.StartsWith("-h", StringComparison.Ordinal);

    private void CheckTarget(string option, string value)
    {
        if (option is HostName or "-h")
        {
            _targets.CheckHost(value);
        }
        else
        {
            _targets.CheckRepository(value);
        }
    }

    private void CheckLongOption(string command, string argument, bool isAfterSeparator)
    {
        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        var name = equals < 0 ? argument : argument[..equals];
        if (name == InsecureStorage)
        {
            throw new InvalidOperationException($"The bridge refuses {InsecureStorage}, because the login belongs in the keyring.");
        }

        if (name.Length > 2 && name is not (Repository or HostName) && IsAbbreviation(name))
        {
            throw new InvalidOperationException("The bridge refuses an abbreviation of --repo, --hostname, or --insecure-storage. Write the whole option.");
        }

        if (equals < 0)
        {
            return;
        }

        if (name is Repository or HostName)
        {
            CheckTarget(name, argument[(equals + 1)..]);
        }
        else if (isAfterSeparator || !TextOptions.Contains(name))
        {
            CheckWord(command, argument[(equals + 1)..]);
        }
    }

    private static bool IsAbbreviation(string name) =>
        Repository.StartsWith(name, StringComparison.Ordinal)
        || HostName.StartsWith(name, StringComparison.Ordinal)
        || InsecureStorage.StartsWith(name, StringComparison.Ordinal);

    /// <summary>
    /// Checks one or more short options that are joined, the last of them perhaps with its value. Only the first letter has a certain meaning,
    /// because whether the rest is a value or more options depends on it.
    /// </summary>
    private void CheckShortOptions(string command, string argument, bool isAfterSeparator)
    {
        var isAuthentication = command == "auth";
        if (argument[1] == 'R' || (isAuthentication && argument[1] == 'h'))
        {
            CheckTarget(argument[..2], argument[(argument[2] == '=' ? 3 : 2)..]);
            return;
        }

        if (!isAfterSeparator && IsTextLetter(command, argument[1]))
        {
            return;
        }

        if (argument.Contains('R', StringComparison.Ordinal) || (isAuthentication && argument.Contains('h', StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("The bridge refuses joined short options that could name a repository or a host. Write each option on its own.");
        }

        if (argument.AsSpan().ContainsAny('/', ':'))
        {
            throw new InvalidOperationException("The bridge refuses this joined value of a short option. Put a space before the value.");
        }
    }

    private static bool IsTextLetter(string command, char letter) => letter switch
    {
        'b' or 'q' or 'H' or 'F' => true,
        't' => command != "auth",
        'f' => command is "api" or "workflow",
        _ => false,
    };

    /// <summary>
    /// Reports whether a word is certainly the value of an option for text. It is not certain when the argument before that option could have
    /// consumed the option.
    /// </summary>
    private static bool IsTextValue(string command, IReadOnlyList<string> arguments, int index)
    {
        if (index < 2 || !IsTextOption(command, arguments[index - 1]))
        {
            return false;
        }

        var before = arguments[index - 2];
        return !before.StartsWith('-', StringComparison.Ordinal)
            || Switches.Contains(before)
            || (before.StartsWith("--", StringComparison.Ordinal) && before.Contains('=', StringComparison.Ordinal));
    }

    private static bool IsTextOption(string command, string argument) =>
        TextOptions.Contains(argument) || (argument.Length == 2 && argument[0] == '-' && IsTextLetter(command, argument[1]));

    private void CheckWord(string command, string word)
    {
        // WHY: The words of auth are scopes and protocols, and the words of search are a query. Neither command takes a host from them.
        if (command is "auth" or "search")
        {
            return;
        }

        // WHY: The option --repos of these commands is a list, and no other word of them can be a repository.
        string[] values = command is "secret" or "variable" ? word.Split(',') : [word];
        foreach (var value in values)
        {
            _targets.CheckWord(value, isBranchOrPath: command is "api" or "pr" or "co" or "release" or "run" or "workflow" or "gist" or "cache");
        }
    }
}
