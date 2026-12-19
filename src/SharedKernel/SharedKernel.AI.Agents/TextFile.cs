using System.Text;
using SharedKernel.IO;

namespace SharedKernel.AI.Agents;

/// <summary>A text file of a workspace.</summary>
/// <param name="Text">The content without its byte order mark.</param>
/// <param name="HasMark">Whether it starts with a byte order mark.</param>
internal sealed record TextFile(string Text, bool HasMark)
{
    private const int MostBytes = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The content.</returns>
    /// <exception cref="AgentToolException">It is missing, too large, or no text.</exception>
    internal static async Task<TextFile> Read(WorkspacePath file, CancellationToken ct)
    {
        Require(file);
        var bytes = await ReadBytes(file, ct).ConfigureAwait(false) ?? throw new AgentToolException($"'{file.Relative}' is larger than 1 MiB.");
        var hasMark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        try
        {
            var text = Utf8.GetString(bytes.AsSpan(hasMark ? Encoding.UTF8.Preamble.Length : 0));
            return text.Contains('\0', StringComparison.Ordinal) ? throw new AgentToolException($"'{file.Relative}' is not UTF-8 text.") : new TextFile(text, hasMark);
        }
        catch (DecoderFallbackException exception)
        {
            throw new AgentToolException($"'{file.Relative}' is not UTF-8 text.", exception);
        }
    }

    /// <summary>Checks that a file exists and is an ordinary file, because opening a pipe would wait forever.</summary>
    /// <param name="file">The file.</param>
    /// <exception cref="AgentToolException">It is not.</exception>
    internal static void Require(WorkspacePath file)
    {
        if (!Path.Exists(file.Full))
        {
            throw new AgentToolException($"'{file.Relative}' does not exist.");
        }

        if (Directory.Exists(file.Full))
        {
            throw new AgentToolException($"'{file.Relative}' is not a file.");
        }

        Guard(file, "is not an ordinary file that can be read", () =>
        {
            if (OperatingSystem.IsLinux())
            {
                using var handle = LinuxRegularFile.OpenRead(file.Full);
            }
        });
    }

    /// <summary>Writes the content in place, so that the file keeps its permissions.</summary>
    /// <param name="file">The file.</param>
    /// <exception cref="AgentToolException">It is too large or cannot be written.</exception>
    internal void Write(WorkspacePath file)
    {
        if (Utf8.GetByteCount(Text) > MostBytes)
        {
            throw new AgentToolException("The text is larger than 1 MiB.");
        }

        Guard(file, "cannot be written", () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file.Full)!);
            File.WriteAllBytes(file.Full, [.. HasMark ? Encoding.UTF8.Preamble : [], .. Utf8.GetBytes(Text)]);
        });
    }

    /// <summary>Does something with a file, and explains a failure without the path on this machine.</summary>
    /// <param name="file">The file.</param>
    /// <param name="problem">What to say when it fails.</param>
    /// <param name="action">What to do.</param>
    /// <exception cref="AgentToolException">It failed.</exception>
    internal static void Guard(WorkspacePath file, string problem, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentToolException($"'{file.Relative}' {problem}.", exception);
        }
    }

    private static async Task<byte[]?> ReadBytes(WorkspacePath file, CancellationToken ct)
    {
        try
        {
            return await BoundedReader.ReadFile(file.Full, MostBytes, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentToolException($"'{file.Relative}' cannot be read.", exception);
        }
    }
}
