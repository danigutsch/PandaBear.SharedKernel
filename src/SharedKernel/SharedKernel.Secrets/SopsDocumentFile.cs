using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Secrets;

/// <summary>Reads the bytes of an encrypted file once, in the exact spelling of its name, or says in public words why it cannot.</summary>
internal static class SopsDocumentFile
{
    private const string Misspelled = "The file does not exist in this spelling.";
    private const string Unreadable = "The file must be a readable, nonempty regular file that is reached without symbolic links.";

    /// <summary>Reads the file under the rule about who can change it. The rules match a path by its text, so another spelling of the name is refused first.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the file or a directory above it, or a link is on the path.</exception>
    public static async Task<(byte[] Ciphertext, string? Problem)> ReadTrusted(string root, string file, int maxBytes, CancellationToken cancellationToken)
    {
        if (SpellingProblem(root, file) is { } problem)
        {
            return ([], problem);
        }

        try
        {
            var ciphertext = await RepositoryFile.Read(
                root, RepositoryPath.Parse(file), $"{file} decides what is delivered", checksWindows: true, maxBytes, cancellationToken).ConfigureAwait(false);
            return ciphertext switch
            {
                null => ([], TooLarge(maxBytes)),
                [] => ([], Unreadable),
                _ => (ciphertext, null),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ([], Unreadable);
        }
    }

    private static string? SpellingProblem(string root, string file)
    {
        try
        {
            using var parent = MoveDirectory.Open(root, file);
            parent.RequireSpelling(Path.GetFileName(file));
            return null;
        }
        catch (InvalidOperationException)
        {
            return Misspelled;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Unreadable;
        }
    }

    private static string TooLarge(int maxBytes) => $"The file is larger than {maxBytes} bytes.";

    /// <summary>Reads the file through directories that are held open, so that no link is followed even when a name changes during the read.</summary>
    public static async Task<(byte[] Ciphertext, string? Problem)> Read(string root, string file, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var parent = MoveDirectory.Open(root, file);
            var name = Path.GetFileName(file);
            parent.RequireSpelling(name);
            using var stream = parent.OpenFile(name);
            var ciphertext = await BoundedReader.ReadToEnd(stream, maxBytes, cancellationToken).ConfigureAwait(false);
            return ciphertext is null ? ([], TooLarge(maxBytes)) : (ciphertext, null);
        }
        catch (InvalidOperationException)
        {
            return ([], Misspelled);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ([], Unreadable);
        }
    }
}
