using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation authorized-keys match</c> command.</summary>
internal static class AuthorizedKeysMatchCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        RootOption root = new(workingDirectory);
        var secretsRoot = SecretsRoot.Option(workingDirectory);
        var device = AuthorizedKeysCommand.Device();
        Option<string> member = new("--member")
        {
            Description = "Name of the top-level member with the keys: a text with one key, or a list of texts.",
            HelpName = "property",
            Required = true,
        };
        Option<string> identity = new("--identity")
        {
            Description = "Absolute path of the age identity file. Needed when documents names an encrypted file.",
            HelpName = "file",
        };
        Command command = new("match", "Compare the public keys of a JSON object on standard input with the declared document of authorizedKeys. Changes nothing.")
        {
            root, secretsRoot, device, member, identity,
        };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, _) =>
        {
            RequireHost(host.Workstation);
            var selected = parseResult.GetRequiredValue(device);
            var directory = FilePaths.ResolveLinks(root.GetExistingDirectory(parseResult));
            var configuration = await WorkstationCommandLine.Configuration(directory, skipsAccessCheck: false, cancellationToken).ConfigureAwait(false);
            var document = WorkstationCommandLine.Required(configuration.Documents?.AuthorizedKeys, "documents.authorizedKeys");

            // WHY: A terminal is refused here, before the program that decrypts starts.
            var input = ProtectedInput.Open(host.OpenInput);
            await using (input.ConfigureAwait(false))
            {
                DocumentReader reader = new(
                    SecretsRoot.Resolve(parseResult.GetValue(secretsRoot), directory), parseResult.GetValue(identity), host.FindSops,
                    async token => await VaultPrograms.Open(directory, host, token).ConfigureAwait(false));
                var keys = await reader.Read(document, Declared, cancellationToken).ConfigureAwait(false);
                if (keys.Device != selected)
                {
                    throw new InvalidOperationException("The document of authorizedKeys is for another device than --device names.");
                }

                var property = parseResult.GetRequiredValue(member);
                var isSame = await ProtectedInput.Read(input, host.InputLimit, json => IsSame(keys, json, property), cancellationToken).ConfigureAwait(false);
                await WorkstationCommandLine.WriteLines(
                    output,
                    $"{AuthorizedKeysCommand.Name}: the keys on standard input {(isSame ? "are" : "differ from")} the declared keys of {selected}").ConfigureAwait(false);
                return isSame ? ToolExitCodes.Success : ToolExitCodes.Failed;
            }
        }).ConfigureAwait(false));
        return command;
    }

    private static void RequireHost(WorkstationHost host)
    {
        WorkstationCommandLine.RequirePlatform(host.IsLinux, "Linux");

        // WHY: The program that decrypts comes from PATH, and the one of the vault can be in the home directory, which the account can change.
        if (host.IsElevated)
        {
            throw new InvalidOperationException("The command reads a private document. Run it without administrator rights.");
        }
    }

    private static InboundKeys Declared(ReadOnlySpan<byte> json)
    {
        try
        {
            return InboundKeys.ParseDocument(json);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"The document of authorizedKeys is not valid: {exception.Message}", exception);
        }
    }

    private static bool IsSame(InboundKeys keys, ReadOnlySpan<byte> json, string member)
    {
        try
        {
            return keys.HasSameKeys(json, member);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"Standard input: {exception.Message}", exception);
        }
    }
}
