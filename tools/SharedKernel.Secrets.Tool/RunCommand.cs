using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds <c>secrets run</c>.</summary>
internal static class RunCommand
{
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
        Argument<string[]> program = new("program")
        {
            Description = "The absolute path of the program, then its arguments. Put -- before it.",
            Arity = ArgumentArity.OneOrMore,
        };
        Command command = new("run", "Run a program with one decrypted value in its environment. The program gets the terminal and only listed variables. The exit code is the program's.")
        {
            program,
            rootOption,
            identityOption,
            secret,
            variable,
            pass,
        };
        SecretsCommandLine.SetRootAction(command, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var identity = await SecretsCommandLine.Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            if (identity is null)
            {
                return ToolExitCodes.NoResult;
            }

            string[] words = parseResult.GetRequiredValue(program);
            string[] passed = parseResult.GetValue(pass) ?? [];
            return await repository.Run(
                new RunSettings
                {
                    Secret = parseResult.GetRequiredValue(secret),
                    IdentityPath = identity,
                    VariableNames = parseResult.GetRequiredValue(variable),
                    PassedVariableNames = passed,
                    HostEnvironment = Held(environment, [.. RunSettings.InheritedVariableNames, .. passed]),
                    Program = words[0],
                    Arguments = words[1..],
                },
                parseResult.InvocationConfiguration.Error,
                cancellationToken).ConfigureAwait(false);
        });
        return command;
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
