using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Secrets;

/// <summary>Reports whether an identity file is private and holds the identities of given recipients. It changes nothing.</summary>
[UnsupportedOSPlatform("windows")]
internal static class IdentityCheckOperation
{
    private static ReadOnlySpan<byte> NativeKeyPrefix => "AGE-SECRET-KEY-"u8;

    /// <summary>Runs the operation and returns its exit code.</summary>
    /// <exception cref="InvalidOperationException">The path or a recipient is invalid, a tool is missing, or the content cannot be judged.</exception>
    /// <exception cref="IOException">The file or a directory on its path cannot be examined.</exception>
    public static async Task<int> Run(Func<IAgeTool> findAge, CheckIdentitySettings settings, TextWriter output, CancellationToken cancellationToken)
    {
        var path = IdentityLocation.Require(settings.IdentityPath);
        AgeRecipient[] recipients = [.. settings.Recipients.Select(IdentityLocation.RequireRecipient)];
        if (Problem(path) is { } problem)
        {
            // WHY: The content of a file that is not private is not judged: the finding stands whatever it holds.
            await EscapedOutput.Line(output, problem, cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }

        await EscapedOutput.Line(output, $"{path}: private identity file", cancellationToken).ConfigureAwait(false);
        if (recipients.Length == 0 && !settings.RequireSingle)
        {
            return ToolExitCodes.Success;
        }

        var held = await Held(findAge(), path, settings.RequireSingle, cancellationToken).ConfigureAwait(false);
        foreach (var recipient in recipients)
        {
            await EscapedOutput.Line(output, $"{path}: {(held.Contains(recipient) ? "holds" : "does not hold")} the identity of {recipient}", cancellationToken).ConfigureAwait(false);
        }

        var isCountAccepted = !settings.RequireSingle || held.Count == 1;
        if (settings.RequireSingle)
        {
            var finding = isCountAccepted
                ? "holds exactly one identity"
                : string.Create(CultureInfo.InvariantCulture, $"holds {held.Count} different identities, but must hold exactly one");
            await EscapedOutput.Line(output, $"{path}: {finding}", cancellationToken).ConfigureAwait(false);
        }

        return isCountAccepted && recipients.All(held.Contains) ? ToolExitCodes.Success : ToolExitCodes.Failed;
    }

    private static string? Problem(string path) =>
        IdentityLocation.DirectoryProblem(Path.GetDirectoryName(path)!)
        ?? (IdentityLocation.Status(path) is { } status ? IdentityLocation.FileProblem(path, status) : $"{path}: does not exist");

    private static async Task<HashSet<AgeRecipient>> Held(IAgeTool age, string path, bool mayBeEmpty, CancellationToken cancellationToken)
    {
        var content = await ReadPrivate(path, mayBeEmpty, cancellationToken).ConfigureAwait(false);
        try
        {
            HashSet<AgeRecipient> held = [];
            foreach (var line in KeyLines(content))
            {
                var recipient = await age.ReadRecipient(content.AsMemory(line), cancellationToken).ConfigureAwait(false);
                held.Add(recipient.IsFailure ? throw new InvalidOperationException($"{path}: {recipient.ErrorDetails.Detail}") : recipient.Value);
            }

            return held;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>Reads the file through one handle whose status is checked again, so that a file swapped in since the first check is not read.</summary>
    private static async Task<byte[]> ReadPrivate(string path, bool mayBeEmpty, CancellationToken cancellationToken)
    {
        // WHY: The path is absolute, so the parent descriptor is not used.
        using var handle = MoveNative.OpenUnix(Libc.AT_FDCWD, path, directory: false);
        if (IdentityLocation.FileProblem(path, UnixFileStatus.Read(handle)) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        // WHY: Without its own buffer the stream leaves no second copy of the keys behind.
        var stream = new FileStream(handle, FileAccess.Read, bufferSize: 0);
        await using (stream.ConfigureAwait(false))
        {
            // WHY: The number of identities in an empty file is known: none.
            if (mayBeEmpty && stream.Length == 0)
            {
                return [];
            }

            return await PlaintextInput.Read(stream, IdentityLocation.MaxBytes, $"{path}: must hold between 1 byte and 16 KiB.", cancellationToken).ConfigureAwait(false);
        }
    }

    private static List<Range> KeyLines(ReadOnlySpan<byte> content)
    {
        List<Range> keys = [];
        foreach (var range in content.Split((byte)'\n'))
        {
            var line = content[range].TrimEnd((byte)'\r');
            if (line.IsEmpty || line[0] == '#')
            {
                continue;
            }

            if (!line.StartsWith(NativeKeyPrefix))
            {
                throw new InvalidOperationException("The identity file has a line that is not a native age identity, so its recipients cannot be derived.");
            }

            keys.Add(range);
        }

        return keys;
    }
}
