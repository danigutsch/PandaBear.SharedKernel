using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>keygen</c> command.</summary>
internal static class KeygenCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="forceOption">The option that makes the change.</param>
    /// <param name="environment">What the command needs from the outside world.</param>
    public static Command Create(Option<bool> forceOption, SecretsCommandLine environment)
    {
        var keygenOutput = new FileOption("--output", environment.WorkingDirectory)
        {
            Aliases = { "-o" },
            Description = "The identity file to create. It must not exist; age-keygen writes it with mode 0600.",
            Required = true,
        };
        var keygen = new Command("keygen", "Create an age identity file and print the public recipient. Previews unless --force is given.")
        {
            keygenOutput,
            forceOption,
        };
        keygen.SetAction(async (parseResult, ct) => await CommandExecution.Repository(environment, environment.WorkingDirectory).CreateIdentity(
            new CreateIdentitySettings
            {
                IdentityPath = parseResult.GetValue(keygenOutput)!,
                Force = parseResult.GetValue(forceOption),
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            ct).ConfigureAwait(false));

        return keygen;
    }
}
