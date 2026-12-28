using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using SharedKernel.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds <c>secrets run</c>.</summary>
internal static class RunCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "run";

    /// <summary>Creates the command.</summary>
    public static Command Create(RootOption rootOption, FileOption identityOption, SecretsEnvironment environment)
    {
        Option<string> secret = new("--secret")
        {
            Description = "The value to decrypt, as file#key.path, relative to the root. The file must have exactly the recipients of its creation rule. Pass this or --value-stdin.",
            HelpName = "file#key.path",
        };
        Option<bool> valueStdin = new("--value-stdin")
        {
            Description = "Read the value from standard input, such as the pipe of a password vault, to its end. One line end after the value is removed. A terminal is refused. The exit code of the command before the pipe is not seen, so a partial value or an error text that it printed is used as the value. The program gets an ended standard input. Takes no --identity, --rules-root or --root.",
        };
        var variable = Names("--variable", "A variable of the program that receives the value. Repeatable.", isRequired: true);
        var pass = Names("--pass", "A further variable of this environment that the program may receive. Repeatable.", isRequired: false);
        DirectoryOption rulesRoot = new("--rules-root", environment.WorkingDirectory)
        {
            Description = "The root with the creation rules, such as a checkout that writers of the encrypted files cannot change. Defaults to the root.",
        };
        Argument<string[]> program = new("program")
        {
            Description = "The absolute path of the program, then its arguments. They must come after --.",
            Arity = ArgumentArity.OneOrMore,
        };
        Command command = new(Name, "Run a program with one secret value in its environment, decrypted from a file or read from standard input. The program gets the terminal and only listed variables. The exit code is the program's.")
        {
            program,
            rootOption,
            identityOption,
            secret,
            valueStdin,
            rulesRoot,
            variable,
            pass,
        };
        command.Validators.Add(result => CheckSource(result, secret, valueStdin, [identityOption, rulesRoot, rootOption]));
        command.SetAction(async (parseResult, cancellationToken) =>
        {
            if (ProgramSeparator.IsMissing(parseResult, program))
            {
                return ProgramSeparator.Refuse(parseResult);
            }

            if (await SecretsCommandLine.OpenRepository(parseResult, rootOption, environment, cancellationToken).ConfigureAwait(false) is not { } repository)
            {
                return RunExitCodes.NotStarted;
            }

            var fromInput = parseResult.GetValue(valueStdin);
            if (fromInput && environment.IsInputTerminal())
            {
                await parseResult.InvocationConfiguration.Error.WriteLineAsync("--value-stdin needs a pipe, and standard input is a terminal. Nothing was read or started.".AsMemory(), cancellationToken).ConfigureAwait(false);
                return RunExitCodes.NotStarted;
            }

            var identity = fromInput ? null : await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            if (identity is null && !fromInput)
            {
                return RunExitCodes.NotStarted;
            }

            string[] words = parseResult.GetRequiredValue(program);
            string[] passed = parseResult.GetValue(pass) ?? [];
            RunSettings settings = new()
            {
                Secret = parseResult.GetValue(secret),
                IdentityPath = identity,
                OpenValue = fromInput ? environment.OpenStandardInput : null,
                RulesRoot = parseResult.GetValue(rulesRoot),
                VariableNames = parseResult.GetRequiredValue(variable),
                PassedVariableNames = passed,
                HostEnvironment = Held(environment, [.. RunSettings.InheritedVariableNames, .. passed]),
                Program = words[0],
                Arguments = words[1..],
            };
            return await Start(repository, settings, parseResult.InvocationConfiguration.Error, cancellationToken).ConfigureAwait(false);
        });
        return command;
    }

    /// <summary>Makes the help of <paramref name="root"/> refuse a run whose program is not after <c>--</c>, because its <c>-h</c> can belong to the program.</summary>
    public static void GuardHelp(RootCommand root, Command run)
    {
        var help = root.Options.OfType<HelpOption>().First();
        help.Action = new RunHelpAction((SynchronousCommandLineAction)help.Action!, run);
    }

    private static Option<string[]> Names(string name, string description, bool isRequired) => new(name)
    {
        Description = description,
        HelpName = "name",
        Required = isRequired,
        AllowMultipleArgumentsPerToken = false,
    };

    private static void CheckSource(CommandResult result, Option<string> secret, Option<bool> valueStdin, Option[] ofEncryptedFile)
    {
        var hasSecret = result.GetResult(secret) is not null;
        if (!result.GetValue(valueStdin))
        {
            if (!hasSecret)
            {
                result.AddError("Pass --secret for a value in an encrypted file, or --value-stdin for a value on standard input.");
            }

            return;
        }

        if (hasSecret)
        {
            result.AddError("Pass either --secret or --value-stdin, not both.");
            return;
        }

        foreach (var option in ofEncryptedFile.Where(option => result.GetResult(option) is { Implicit: false }))
        {
            result.AddError($"{option.Name} needs --secret: --value-stdin reads no encrypted file.");
        }
    }

    private static async Task<int> Start(SecretsRepository repository, RunSettings settings, TextWriter error, CancellationToken cancellationToken)
    {
        try
        {
            return await repository.Run(settings, error, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // WHY: A started program gives its own exit code or RunExitCodes.Killed, so this cancellation came before the start.
            await error.WriteLineAsync("The command was canceled. The program was not started.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return RunExitCodes.NotStarted;
        }
    }

    private static Dictionary<string, string> Held(SecretsEnvironment environment, IEnumerable<string> names)
    {
        Dictionary<string, string> held = new(StringComparer.Ordinal);
        foreach (var name in names.Where(static name => name.Length > 0))
        {
            if (environment.GetEnvironmentVariable(name) is { } value)
            {
                held[name] = value;
            }
        }

        return held;
    }
}
