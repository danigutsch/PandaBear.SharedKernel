using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>
/// The <c>workstation git-keyring</c> command, a <see href="https://git-scm.com/docs/gitcredentials#_custom_helpers">credential helper of
/// Git</see> that keeps credentials in the keyring of the desktop session. It asks no one and opens no terminal.
/// </summary>
internal static class GitKeyringCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="host">The host.</param>
    public static Command Create(ToolHost host)
    {
        Argument<string> operation = new("operation") { Description = "The operation that Git names: get, store, or erase. Any other one does nothing." };
        Command command = new("git-keyring", "Answer Git as a credential helper that keeps credentials in the keyring of the desktop session.") { operation };
        command.SetAction(async (parseResult, cancellationToken) => await WorkstationCommandLine.Execute(parseResult, async (_, _) =>
        {
            WorkstationCommandLine.RequirePlatform(host.Workstation.IsLinux, "Linux");
            var requested = parseResult.GetValue(operation);

            // WHY: Git requires a helper to ignore an operation that it does not know. Without a session bus there is no keyring, and an
            // answer of nothing lets Git go on to its next helper.
            if (requested is not ("get" or "store" or "erase") || string.IsNullOrEmpty(host.SessionBus))
            {
                return ToolExitCodes.Success;
            }

            if (!File.Exists(host.SecretTool))
            {
                throw new InvalidOperationException($"{host.SecretTool} is missing. Install the package libsecret-tools.");
            }

            using var request = await Read(host, cancellationToken).ConfigureAwait(false);
            if (request.Protocol is { } protocol && request.Host is { } address)
            {
                await Run(requested, new SecretToolKeyring(host.SecretTool, host.RunKeyring), request, protocol, address, host.OpenOutput, cancellationToken).ConfigureAwait(false);
            }

            return ToolExitCodes.Success;
        }).ConfigureAwait(false));
        return command;
    }

    private static async Task<GitKeyringRequest> Read(ToolHost host, CancellationToken cancellationToken)
    {
        var input = host.OpenInput()
            ?? throw new InvalidOperationException("git-keyring reads the description of a credential from standard input, as Git writes it.");
        await using (input.ConfigureAwait(false))
        {
            return await ProtectedInput.Read(input, host.InputLimit, GitKeyringRequest.Parse, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task Run(
        string operation, SecretToolKeyring keyring, GitKeyringRequest request, string protocol, string host, Func<Stream> openOutput, CancellationToken cancellationToken)
    {
        if (operation == "store")
        {
            if (request.UserName is { } userName && request.Password is { } password)
            {
                await keyring.Store(protocol, host, userName, password, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (operation == "erase" && request.Password is null)
        {
            await keyring.Clear(protocol, host, request.UserName, cancellationToken).ConfigureAwait(false);
            return;
        }

        using var item = await keyring.Find(protocol, host, request.UserName, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return;
        }

        if (operation == "get")
        {
            await Answer(openOutput(), item, cancellationToken).ConfigureAwait(false);
        }
        else if (CryptographicOperations.FixedTimeEquals(item.Password, request.Password))
        {
            // WHY: Git tells every helper to erase a credential that a server refused, also one that another helper answered. Only the
            // password that Git names is erased, as the helpers of Git do, so a refused password of another source keeps this one.
            await keyring.Clear(protocol, host, item.UserName, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task Answer(Stream output, GitKeyringItem item, CancellationToken cancellationToken)
    {
        byte[] answer = [.. "username="u8, .. Encoding.UTF8.GetBytes(item.UserName), .. "\npassword="u8, .. item.Password, (byte)'\n'];
        try
        {
            await output.WriteAsync(answer, cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(answer);
        }
    }
}
