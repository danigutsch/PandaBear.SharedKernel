using System.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes a generated file atomically, or in check mode compares it with the committed copy and writes nothing.</summary>
internal static class GeneratedFilePublisher
{
    private const int MaxBytes = 4 * 1_048_576;

    /// <summary>Publishes or checks one file.</summary>
    /// <param name="io">The invocation's writers.</param>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="file">The generated file.</param>
    /// <param name="check">Whether to compare instead of write.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>0 when the file was written or matches, 1 when it is stale or missing.</returns>
    /// <exception cref="IOException">The file cannot be read or written.</exception>
    /// <exception cref="InvalidOperationException">The path or one of its parent directories is a symbolic link.</exception>
    internal static async Task<int> Publish(InvocationConfiguration io, string directory, GeneratedFile file, bool check, CancellationToken ct)
    {
        var path = RepositoryPath.Parse(file.Output).ResolveUnder(directory);
        var exists = File.Exists(path);
        var current = exists ? await BoundedReader.ReadFile(path, MaxBytes, ct).ConfigureAwait(false) : null;
        var same = current is not null && current.AsSpan().SequenceEqual(file.Content);
        if (check)
        {
            var message = same ? $"OK {file.Output} matches the declarations" : $"{file.Output} is {(exists ? "stale" : "missing")} \u2014 render it again";
            await (same ? io.Output : io.Error).WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
            return same ? 0 : 1;
        }

        if (!same)
        {
            Write(path, file, ct);
        }

        await io.Output.WriteLineAsync($"{(same ? "unchanged" : "wrote")} {file.Output}".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static void Write(string path, GeneratedFile file, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (file.Private)
        {
            SecureFile.WriteAllBytes(path, file.Content, overwrite: true, ct);
        }
        else
        {
            AtomicFile.Replace(path, file.Content);
        }
    }
}
