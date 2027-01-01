using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>What Git and a <see href="https://git-scm.com/docs/gitcredentials#_custom_helpers">credential helper</see> send each other.</summary>
public static class GitCredentialExchange
{
    /// <summary>Reads the description of a credential that Git writes.</summary>
    /// <param name="openInput">Opens standard input, or returns <see langword="null"/> when it is a terminal.</param>
    /// <param name="limit">How long standard input may take until it ends.</param>
    /// <param name="command">The name of the command, for a message.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">There is no standard input, or the description is not valid.</exception>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task<GitCredentialRequest> Read(Func<Stream?> openInput, TimeSpan limit, string command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(openInput);
        var input = openInput()
            ?? throw new InvalidOperationException($"{command} reads the description of a credential from standard input, as Git writes it.");
        await using (input.ConfigureAwait(false))
        {
            return await ProtectedInput.Read(input, limit, GitCredentialRequest.Parse, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Answers a user name and a password.</summary>
    /// <param name="output">Where Git reads the answer.</param>
    /// <param name="userName">The user name, without a control character.</param>
    /// <param name="password">The password, without a control character.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task Answer(Stream output, string userName, ReadOnlyMemory<byte> password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(userName);
        byte[] answer = [.. "username="u8, .. Encoding.UTF8.GetBytes(userName), .. "\npassword="u8, .. password.Span, (byte)'\n'];
        try
        {
            await output.WriteAsync(answer, ct).ConfigureAwait(false);
            await output.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(answer);
        }
    }
}
