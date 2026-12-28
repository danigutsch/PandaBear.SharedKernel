using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation authorized-keys</c> command.</summary>
internal static class AuthorizedKeysCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        Option<string> device = new("--device")
        {
            Description = "Name of this device. The document must be for the same one.",
            HelpName = "name",
            Required = true,
        };
        Command command = new("authorized-keys", "Let the public keys of the JSON document on standard input log in to this account. Keeps every other entry.");
        return StepCommand.Create(command, workingDirectory, [device], async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.Workstation.IsLinux, "Linux");
            var declaration = WorkstationCommandLine.Required(request.Configuration.AuthorizedKeys, "authorizedKeys");
            var keys = await ProtectedInput.Read(host.OpenInput, host.InputLimit, InboundKeys.ParseDocument, cancellationToken).ConfigureAwait(false);
            var selected = request.ParseResult.GetRequiredValue(device);
            if (keys.Device != selected)
            {
                throw new InvalidOperationException("The document on standard input is for another device than --device names.");
            }

            AuthorizedKeysStep step = new(declaration, keys, selected, host.Workstation.RequireHome());
            return await StepCommand.Run(step, request, mayElevate: false, cancellationToken).ConfigureAwait(false);
        });
    }
}
