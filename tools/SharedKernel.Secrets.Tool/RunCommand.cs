using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using SharedKernel.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds <c>secrets run</c>.</summary>
internal static class RunCommand
{
    /// <summary>The name of the command.</summary>
    public const string Name = "run";

    /// <summary>Creates the command.</summary>
    public static Command Create(RootOption rootOption, Option<string> identityOption, SecretsEnvironment environment)
    {
        Option<string> secret = new("--secret")
        {
            Description = "The value to decrypt, as file#key.path, relative to the root. The file must have exactly the recipients of its creation rule.",
            HelpName = "file#key.path",
            Required = true,
        };
        Option<string[]> variable = new("--variable")
        {
            Description = "A variable of the program that receives the value. Repeatable.",
            HelpName = "name",
            Required = true,
            AllowMultipleArgumentsPerToken = false,
        };
        Option<string[]> pass = new("--pass")
        {
            Description = "A further variable of this environment that the program may receive. Repeatable.",
            HelpName = "name",
            AllowMultipleArgumentsPerToken = false,
        };
        DirectoryOption rulesRoot = new("--rules-root", environment.WorkingDirectory)
        {
            Description = "The root with the creation rules, such as a checkout that writers of the encrypted files cannot change. Defaults to the root.",
        };
        Argument<string[]> program = new("program")
        {
            Description = "The absolute path of the program, then its arguments. They must come after --.",
            Arity = ArgumentArity.OneOrMore,
        };
        Command command = new(Name, "Run a program with one decrypted value in its environment. The program gets the terminal and only listed variables. The exit code is the program's.")
        {
            program,
            rootOption,
            identityOption,
            secret,
            rulesRoot,
            variable,
            pass,
        };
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

            var identity = await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            if (identity is null)
            {
                return RunExitCodes.NotStarted;
            }

            string[] words = parseResult.GetRequiredValue(program);
            string[] passed = parseResult.GetValue(pass) ?? [];
            RunSettings settings = new()
            {
                Secret = parseResult.GetRequiredValue(secret),
                IdentityPath = identity,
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
