using System.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation tailscale</c> command.</summary>
internal static class TailscaleCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        var command = Mode(workingDirectory, host);
        command.Subcommands.Add(SignIn(workingDirectory, host));
        return command;
    }

    private static Command Mode(string workingDirectory, WorkstationHost host) => StepCommand.Create(
        new Command("tailscale", "Keep Tailscale of Windows connected while nobody is signed in."),
        workingDirectory,
        [],
        async (request, cancellationToken) =>
        {
            WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
            return await StepCommand.Run(request.Steps(host).Tailscale(), request, host.IsElevated, cancellationToken).ConfigureAwait(false);
        });

    /// <summary>Creates the command that signs in. It reads no configuration, so a new host needs none.</summary>
    private static Command SignIn(string workingDirectory, WorkstationHost host)
    {
        var allowElevation = SudoStepCommand.AllowElevation();
        return StepCommand.CreateModes(
            new Command("sign-in", "Sign this host in to its tailnet on Windows or Linux. apply waits until you have completed the sign-in in a browser."),
            workingDirectory,
            [allowElevation],
            async (request, cancellationToken) =>
            {
                if (host.IsWindows || !request.Apply)
                {
                    return await Run(null).ConfigureAwait(false);
                }

                if (!request.ParseResult.GetValue(allowElevation))
                {
                    throw new InvalidOperationException("The sign-in changes the host as root. Add --allow-elevation to allow sudo.");
                }

                SudoProcessRunner sudo = new(host.Changer);
                return await SudoStepCommand.RunElevated(async () => await Run(sudo).ConfigureAwait(false), request, sudo, host).ConfigureAwait(false);

                async Task<int> Run(SudoProcessRunner? runner) => await StepCommand.Run(
                    WorkstationSteps.TailscaleSignIn(host, runner, line => request.Output.WriteLine(ControlCharacters.Escape(line))),
                    request,
                    mayElevate: runner is not null,
                    cancellationToken).ConfigureAwait(false);
            });
    }
}
