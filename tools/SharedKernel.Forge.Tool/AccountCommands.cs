using System.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Forge.Tool;

/// <summary>The <c>account</c> commands: create an account of a type that the tool knows, and an access token for it.</summary>
internal sealed class AccountCommands
{
    private readonly ForgeToolServices _services;
    private readonly Argument<string> _name = new("name") { Description = "Name of the account, such as someone-agents." };
    private readonly Option<string> _type = new("--type") { Description = "Type of the account, which decides its rights. An agent is restricted, is no administrator, and has no repositories or organizations of its own.", Required = true };
    private readonly Option<string> _email = new("--email") { Description = "Email address of the account. It links commits to the account and needs no mailbox.", HelpName = "address", Required = true };
    private readonly Option<string> _administrator = new("--admin") { Description = "Administrator of the instance, who sends the requests. The first line of standard input is the password.", HelpName = "name", Required = true };
    private readonly ForgeOption _forge = new("Address of the Forgejo instance, such as https://codeberg.org. It receives the password of the administrator, so it is never read from a Git remote.", ForgeKind.Forgejo) { Required = true };
    private readonly Option<bool> _force = new("--force") { Description = "Create the account. Without it, the command only previews." };
    private readonly Option<string> _title = new("--title") { Description = "Title of the token on the forge, such as agent-desk. An account can have each title once.", HelpName = "title", Required = true };
    private readonly Option<string[]> _scopes = new("--scope") { Description = "What the token allows. Repeat the option for each scope. Forgejo gives every right to a token without a scope, so one is required.", HelpName = "scope", Required = true };
    private readonly Option<string> _output = new("--output") { Description = "New file that gets the token. The token is never printed.", HelpName = "path", Required = true };
    private readonly Option<bool> _forceToken = new("--force") { Description = "Create the token. Without it, the command only previews." };

    private AccountCommands(ForgeToolServices services) => _services = services;

    /// <summary>Creates the command group.</summary>
    public static Command Create(ForgeToolServices services)
    {
        var commands = new AccountCommands(services);
        commands.AddRules();
        return new Command("account", "Manage the accounts of an instance.")
        {
            commands.BuildCreate(),
            new Command("token", "Manage the access tokens of an account.") { commands.BuildCreateToken() },
        };
    }

    private void AddRules()
    {
        _type.AcceptOnlyFromAmong(AgentAccounts.Type);
        _name.Validators.Add(static result =>
        {
            if (!IsAccountName(result.GetValueOrDefault<string>()))
            {
                result.AddError("The account name must start with an ASCII letter or digit and hold only ASCII letters, digits, '-', '_' and '.'.");
            }
        });
        _scopes.AcceptOnlyFromAmong(AgentAccounts.TokenScopes);
        _title.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string>() is not { } title || string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl))
            {
                result.AddError("The title must not be empty and must not hold a control character.");
            }
        });
    }

    private Command BuildCreate()
    {
        var command = new Command("create", "Create an account of the given type. An account of that type that exists with the same name and email gets its limits again; any other account with the name is refused. A preview unless --force is given.")
        {
            _name, _type, _email, _administrator, _forge, _force,
        };
        command.SetAction(async (parseResult, cancellationToken) =>
            await CommandExecution.Execute(parseResult, async () => await Run(parseResult, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private Command BuildCreateToken()
    {
        var command = new Command("create", "Create an access token for an agent and write it to a new file. Every other account is refused. A preview unless --force is given.")
        {
            _name, _title, _scopes, _output, _administrator, _forge, _forceToken,
        };
        command.SetAction(async (parseResult, cancellationToken) =>
            await CommandExecution.Execute(parseResult, async () => await RunToken(parseResult, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false));
        return command;
    }

    private async Task<bool> RunToken(ParseResult parseResult, CancellationToken cancellationToken)
    {
        var name = parseResult.GetRequiredValue(_name);
        var title = parseResult.GetRequiredValue(_title);
        var scopes = parseResult.GetRequiredValue(_scopes).Distinct(StringComparer.Ordinal).ToArray();
        var forgejo = parseResult.GetRequiredValue(_forge).Server;
        var output = Path.GetFullPath(parseResult.GetRequiredValue(_output));
        var report = CommandExecution.Reporter(parseResult.InvocationConfiguration.Output);

        // WHY: the forge shows a token once, so a file that cannot be written is found before there is a token.
        if (Path.Exists(output) || !Directory.Exists(Path.GetDirectoryName(output)))
        {
            throw new InvalidDataException($"{output} must be a new file in a directory that exists. Nothing was changed.");
        }

        using var accounts = new AgentAccounts(_services, forgejo, parseResult.GetRequiredValue(_administrator), await ReadPassword(cancellationToken).ConfigureAwait(false));
        if (!await accounts.Exists(name, email: null, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidDataException($"{name} does not exist at {forgejo}. Create the account first.");
        }

        var description = $"the token {title} ({string.Join(", ", scopes)}) for {name} at {forgejo}";
        if (!parseResult.GetValue(_forceToken))
        {
            report($"would create {description} and write it to {output}");
            report("Preview only; nothing was changed. Pass --force to change the forge.");
            return true;
        }

        var token = await accounts.CreateToken(name, title, scopes, cancellationToken).ConfigureAwait(false);
        try
        {
            SecureFile.WriteAllText(output, token.Value + "\n", overwrite: false);
        }
        catch (IOException exception)
        {
            await accounts.DeleteToken(name, token, CancellationToken.None).ConfigureAwait(false);
            throw new IOException($"The token was deleted again, because it could not be written: {exception.Message}", exception);
        }

        report($"created {description}, with the id {token.Id}");
        report($"wrote it to {output}");
        return true;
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
