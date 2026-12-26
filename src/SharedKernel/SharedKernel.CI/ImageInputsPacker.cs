using System.Formats.Tar;
using System.Security.Cryptography;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Writes the listed inputs of a job image as one reproducible tar archive.</summary>
internal static class ImageInputsPacker
{
    private const int BufferSize = 81_920;

    /// <summary>Writes the archive of <paramref name="listed"/> to the new file <paramref name="path"/> and returns its length and SHA-256.</summary>
    public static async Task<(long Bytes, string Hash)> Write(SortedDictionary<string, string> listed, string inputs, string path, CancellationToken ct)
    {
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            var writer = new TarWriter(file, TarEntryFormat.Gnu, leaveOpen: true);
            await using (writer.ConfigureAwait(false))
            {
                foreach (var (name, hash) in listed)
                {
                    await WriteInput(writer, inputs, name, hash, ct).ConfigureAwait(false);
                }
            }

            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            return (file.Length, Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)));
        }
    }

    // The list has validated the name as a relative path without parent segments, so it stays in the directory.
    private static async Task WriteInput(TarWriter writer, string inputs, string name, string hash, CancellationToken ct)
    {
        var path = Path.Join(inputs, name);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"{ControlCharacters.Escape(name)} is not in the inputs directory.");
        }

        // WHY: The file is hashed and written through one handle that refuses writers, so the archive holds the verified bytes.
        var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (input.ConfigureAwait(false))
        {
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(input, ct).ConfigureAwait(false)), hash, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{ControlCharacters.Escape(name)} does not match its SHA-256 in {ImageInputList.FileName}.");
            }

            input.Position = 0;
            await ReproducibleTar.WriteFile(writer, name, input, ct).ConfigureAwait(false);
        }
    }
}
