using System.CommandLine;
using System.Net.Http.Headers;
using SharedKernel.CommandLine;
using SharedKernel.GitHub;
using SharedKernel.GitHubApp;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation guest-vm token</c> command.</summary>
internal static class GuestTokenCommand
{
    /// <summary>The exit code only when GitHub or the guest did not answer (<c>EX_TEMPFAIL</c>). A later run may pass.</summary>
    private const int NoAnswer = 75;

    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, ToolHost host)
    {
        RootOption root = new(workingDirectory);
        DirectoryOption credentials = new(
            "--credentials",
            "Directory that holds github-app.pem and github-app.json. Defaults to the directory of guestVm.access.",
            workingDirectory);
        Command command = new("token", "Create a short-lived GitHub token for the declared repositories and deliver it into the guest. Needs no sudo.") { root, credentials };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (output, error) =>
        {
            WorkstationCommandLine.RequirePlatform(host.Workstation.IsLinux, "Linux");
            var directory = FilePaths.ResolveLinks(root.GetExistingDirectory(parseResult));
            var configuration = await WorkstationCommandLine.Configuration(directory, checksAccessOnWindows: true, cancellationToken).ConfigureAwait(false);
            var delivery = GuestTokenDelivery.Create(configuration, host.Workstation, [.. host.Self, GuestVmCommand.Name, GuestConnectCommand.Name]);
            try
            {
                await delivery.Check(cancellationToken).ConfigureAwait(false);
                var token = await Mint(delivery, parseResult.GetValue(credentials) ?? delivery.AccessDirectory, host, cancellationToken).ConfigureAwait(false);
                await delivery.Deliver(token, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is TimeoutException or GitHubAppException { Failure: GitHubAppFailure.Unreachable })
            {
                await WorkstationCommandLine.WriteLines(error, exception.Message).ConfigureAwait(false);
                return NoAnswer;
            }

            await WorkstationCommandLine.WriteLines(output, $"{GuestVmCommand.Name}: delivered a token for {string.Join(", ", delivery.Repositories)}").ConfigureAwait(false);
            return ToolExitCodes.Success;
        }).ConfigureAwait(false));
        return command;
    }

    private static async Task<string> Mint(GuestTokenDelivery delivery, string credentials, ToolHost host, CancellationToken cancellationToken)
    {
        CredentialFiles files = new(credentials);
        RequirePrivate(files.KeyPath);
        RequirePrivate(files.SettingsPath);
        using var identity = files.Load();

        // WHY: A redirect could take the signed request to another host.
        using var transport = host.GitHubHandler ?? new SocketsHttpHandler { AllowAutoRedirect = false };
        using GuestTokenAnswer answer = new(transport, delivery.Repositories, delivery.Permissions);
        using var client = GitHubApiClient.Create(answer, new ProductInfoHeaderValue("sharedkernel-workstation", "1.0"), token: null);
        string token;
        try
        {
            token = await InstallationToken.Mint(client, identity, delivery.Permissions, TimeProvider.System, delivery.Repositories, cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubAppException) when (answer.Problem is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        return answer.Problem is { } refusal ? throw new InvalidOperationException(refusal) : token;
    }

    /// <summary>Checks a file of the credentials before it is read. A missing one is reported by the read.</summary>
    /// <exception cref="InvalidOperationException">Another account can reach the file, or it is something else than a file.</exception>
    private static void RequirePrivate(string path)
    {
        // WHY: The command needs Linux, which it checked before.
        if (OperatingSystem.IsWindows() || !Path.Exists(path))
        {
            return;
        }

        if (UnixFileStatus.ReadPath(path) is not { Type: UnixFileType.RegularFile, IsOwnedByCurrentUser: true, IsOwnerOnly: true })
        {
            throw new InvalidOperationException(
                $"{Path.GetFileName(path)} in the directory of the credentials must be a file of yours, no link, that only you can read. No token was created.");
        }
    }
}
