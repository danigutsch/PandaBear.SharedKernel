using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Unicode;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Writes one native age identity from a stream to a new private file. It never overwrites and never reports key material.</summary>
[UnsupportedOSPlatform("windows")]
internal static class IdentityRestoreOperation
{
    private const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Runs the operation and returns its exit code.</summary>
    /// <exception cref="InvalidOperationException">The destination or the input is refused, or a tool is missing or failed.</exception>
    /// <exception cref="IOException">The destination cannot be examined or written.</exception>
    public static async Task<int> Run(Func<IAgeTool> findAge, RestoreIdentitySettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var path = IdentityLocation.Require(settings.IdentityPath);
        var expected = settings.Recipient is null ? null : IdentityLocation.RequireRecipient(settings.Recipient);
        var directory = Path.GetDirectoryName(path)!;
        RequirePrivate(directory);
        if (IdentityLocation.Status(path) is not null)
        {
            return await Exists(path, error, cancellationToken).ConfigureAwait(false);
        }

        if (!settings.Force)
        {
            await EscapedOutput.Line(output, $"Preview: would write the identity from standard input to {path} with mode 0600.", cancellationToken).ConfigureAwait(false);
            await EscapedOutput.Line(output, "Standard input was not read and nothing was written. Run again with --force to restore it.", cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }

        var age = findAge();
        var identity = await ReadIdentity(settings.OpenIdentity, cancellationToken).ConfigureAwait(false);
        try
        {
            var recipient = await age.ReadRecipient(identity, cancellationToken).ConfigureAwait(false);
            if (recipient.IsFailure)
            {
                throw new InvalidOperationException(recipient.ErrorDetails.Detail);
            }

            if (expected is not null && !expected.Equals(recipient.Value))
            {
                await EscapedOutput.Line(error, $"The input is not the identity of {expected}; nothing was written.", cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.Failed;
            }

            Directory.CreateDirectory(directory, PrivateDirectory);
            RequirePrivate(directory);
            if (!SecureFile.TryCreate(path, identity, cancellationToken))
            {
                return await Exists(path, error, cancellationToken).ConfigureAwait(false);
            }

            await EscapedOutput.Line(output, $"Public recipient: {recipient.Value}", cancellationToken).ConfigureAwait(false);
            await EscapedOutput.Line(output, $"Identity file written to {path} (mode 0600).", cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Success;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(identity);
        }
    }

    private static void RequirePrivate(string directory)
    {
        if (IdentityLocation.DirectoryProblem(directory) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }
    }

    private static async Task<byte[]> ReadIdentity(Func<Stream> open, CancellationToken cancellationToken)
    {
        var input = open();
        await using (input.ConfigureAwait(false))
        {
            var identity = await PlaintextInput.Read(input, IdentityLocation.MaxBytes, "Standard input must hold between 1 byte and 16 KiB of age identity text.", cancellationToken).ConfigureAwait(false);
            if (Utf8.IsValid(identity))
            {
                return identity;
            }

            CryptographicOperations.ZeroMemory(identity);
            throw new InvalidOperationException("Standard input is not UTF-8 text.");
        }
    }

    private static async Task<int> Exists(string path, TextWriter error, CancellationToken cancellationToken)
    {
        await EscapedOutput.Line(error, $"{path}: already exists; it is never overwritten. Check it with 'identity check'.", cancellationToken).ConfigureAwait(false);
        return AgeIdentityFiles.AlreadyExists;
    }
}
