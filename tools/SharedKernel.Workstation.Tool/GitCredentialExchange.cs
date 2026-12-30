using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation.Tool;

/// <summary>What Git and a <see href="https://git-scm.com/docs/gitcredentials#_custom_helpers">credential helper</see> send each other.</summary>
internal static class GitCredentialExchange
{
    /// <summary>Reads the description of a credential that Git writes.</summary>
    /// <param name="host">The host.</param>
    /// <param name="command">The name of the command, for a message.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">There is no standard input, or the description is not valid.</exception>
    public static async Task<GitCredentialRequest> Read(ToolHost host, string command, CancellationToken cancellationToken)
    {
        var input = host.OpenInput()
            ?? throw new InvalidOperationException($"{command} reads the description of a credential from standard input, as Git writes it.");
        await using (input.ConfigureAwait(false))
        {
            return await ProtectedInput.Read(input, host.InputLimit, GitCredentialRequest.Parse, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Answers a user name and a password.</summary>
    /// <param name="output">Where Git reads the answer.</param>
    /// <param name="userName">The user name, without a control character.</param>
    /// <param name="password">The password, without a control character.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static async Task Answer(Stream output, string userName, byte[] password, CancellationToken cancellationToken)
    {
        byte[] answer = [.. "username="u8, .. Encoding.UTF8.GetBytes(userName), .. "\npassword="u8, .. password, (byte)'\n'];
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
