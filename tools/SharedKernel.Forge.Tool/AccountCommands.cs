using System.CommandLine;

namespace SharedKernel.Forge.Tool;

/// <summary>The <c>account</c> commands: create an account of a type that the tool knows.</summary>
internal sealed class AccountCommands
{
    private readonly ForgeToolServices _services;
    private readonly Argument<string> _name = new("name") { Description = "Name of the account, such as someone-agents." };
    private readonly Option<string> _type = new("--type") { Description = "Type of the account, which decides its rights. An agent is restricted, is no administrator, and has no repositories or organizations of its own.", Required = true };
    private readonly Option<string> _email = new("--email") { Description = "Email address of the account. It links commits to the account and needs no mailbox.", HelpName = "address", Required = true };
    private readonly Option<string> _administrator = new("--admin") { Description = "Administrator of the instance that creates the account. The first line of standard input is the password.", HelpName = "name", Required = true };
    private readonly ForgeOption _forge = new("Address of the Forgejo instance, such as https://codeberg.org. It receives the password of the administrator, so it is never read from a Git remote.", ForgeKind.Forgejo) { Required = true };
    private readonly Option<bool> _force = new("--force") { Description = "Create the account. Without it, the command only previews." };

    private AccountCommands(ForgeToolServices services) => _services = services;

    /// <summary>Creates the command group.</summary>
    public static Command Create(ForgeToolServices services) => new("account", "Manage the accounts of an instance.") { new AccountCommands(services).BuildCreate() };

    private Command BuildCreate()
    {
        _type.AcceptOnlyFromAmong(AgentAccounts.Type);
        _name.Validators.Add(static result =>
        {
            if (!IsAccountName(result.GetValueOrDefault<string>()))
            {
                result.AddError("The account name must start with an ASCII letter or digit and hold only ASCII letters, digits, '-', '_' and '.'.");
            }
        });
        var command = new Command("create", "Create an account of the given type. An account of that type that exists with the same name and email gets its limits again; any other account with the name is refused. A preview unless --force is given.")
        {
            _name, _type, _email, _administrator, _forge, _force,
        };
        command.SetAction(async (parseResult, cancellationToken) =>
            await CommandExecution.Execute(parseResult, async () => await Run(parseResult, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private async Task<bool> Run(ParseResult parseResult, CancellationToken cancellationToken)
    {
        var name = parseResult.GetRequiredValue(_name);
        var email = parseResult.GetRequiredValue(_email);
        var forgejo = parseResult.GetRequiredValue(_forge).Server;
        var report = CommandExecution.Reporter(parseResult.InvocationConfiguration.Output);
        using var accounts = new AgentAccounts(_services, forgejo, parseResult.GetRequiredValue(_administrator), await ReadPassword(cancellationToken).ConfigureAwait(false));

        var exists = await accounts.Exists(name, email, cancellationToken).ConfigureAwait(false);
        if (!parseResult.GetValue(_force))
        {
            report(exists ? $"{name} is an agent at {forgejo}; would limit it again" : $"would create the agent {name} <{email}> at {forgejo}");
            report("Preview only; nothing was changed. Pass --force to change the forge.");
            return true;
        }

        if (!exists)
        {
            await accounts.Create(name, email, cancellationToken).ConfigureAwait(false);
            report($"created the agent {name} <{email}> at {forgejo}");
        }

        await accounts.Limit(name, cancellationToken).ConfigureAwait(false);
        report($"limited {name}: restricted, no administrator, no repositories or organizations of its own");
        return true;
    }

    private async Task<string> ReadPassword(CancellationToken cancellationToken)
    {
        var password = _services.Input is null ? null : await _services.Input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        return string.IsNullOrEmpty(password) || password.Any(char.IsControl)
            ? throw new InvalidDataException("The password of the administrator must be the first line of standard input, from a pipe or a file. It is missing, empty or holds a control character.")
            : password;
    }

    // The name becomes a segment of a path, so a name of dots only must not pass.
    private static bool IsAccountName(string? name) =>
        !string.IsNullOrEmpty(name) && char.IsAsciiLetterOrDigit(name[0]) && name.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
}
