using System.Text.RegularExpressions;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Moves the existing ciphertext inode after checking its format and both effective creation rules.</summary>
internal static class MoveOperation
{
    /// <summary>Returns the new repository-relative path once publication succeeds.</summary>
    public static async Task<Result<string>> Run(string root, string source, string destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            if (!(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()))
            {
                return Result.Error<string>("Exclusive file moves are unavailable on this operating system.");
            }

            var format = CiphertextMovePolicy.Format(source);
            if (CiphertextMovePolicy.Format(destination) != format || string.Equals(source, destination, StringComparison.Ordinal))
            {
                return Result.Error<string>("Choose a different path in the same encrypted file format.");
            }

            return await Move(root, source, destination, format, token).ConfigureAwait(false);
        }
        catch (InvalidOperationException error)
        {
            return Result.Error<string>(error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or RegexMatchTimeoutException
            or DllNotFoundException or EntryPointNotFoundException or NotSupportedException)
        {
            return Result.Error<string>("The encrypted file could not be moved. Check the source, destination and exclusive rename support.");
        }
    }

    private static async Task<Result<string>> Move(string root, string source, string destination, SopsFormat? format, CancellationToken token)
    {
        using var from = MoveDirectory.Open(root, source);
        using var to = MoveDirectory.Open(root, destination);
        return await Publish(root, source, destination, from, to, format, token).ConfigureAwait(false);
    }

    private static async Task<Result<string>> Publish(string root, string source, string destination, MoveDirectory from, MoveDirectory to, SopsFormat? format, CancellationToken token)
    {
        string name = Path.GetFileName(source);
        string newName = Path.GetFileName(destination);
        from.RequireSpelling(name);
        if (File.Exists(Path.Join(root, destination)) || Directory.Exists(Path.Join(root, destination)))
        {
            return Result.Error<string>("The destination already exists.");
        }

        // WHY: reject invalid sources and rule changes before displacing anything.
        await CiphertextMovePolicy.Check(root, source, destination, from, name, format, token).ConfigureAwait(false);
        await from.RenameChecked(source, to, newName, async pending =>
        {
            // WHY: validate the captured file, not just the previously observed source name.
            await CiphertextMovePolicy.Check(root, source, destination, from, pending, format, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }).ConfigureAwait(false);
        return Result.Ok(destination);
    }
}
