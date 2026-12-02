using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SharedKernel.IO;

namespace SharedKernel.Secrets;

internal sealed partial class MoveDirectory
{
    /// <summary>Compares held Unix directories. On Windows the retained directory chain denies delete sharing.</summary>
    internal bool IsSameDirectory(MoveDirectory other) => OperatingSystem.IsWindows()
        || MoveNative.Identity(handles[^1]) == MoveNative.Identity(other.handles[^1]);

    /// <summary>Stages the complete replacement and publishes only the exact file captured from this directory.</summary>
    /// <exception cref="InvalidOperationException">The captured file or its mode has changed.</exception>
    internal async Task ReplaceReviewed(string name, byte[] original, string updated, CancellationToken token)
    {
        var mode = await CheckOriginal(name, original, token).ConfigureAwait(false);
        using var handle = CreateTemporary(out string temporary);
        bool installed = false;
        try
        {
            using (var staged = new FileStream(handle, FileAccess.Write))
            {
                await staged.WriteAsync(Encoding.UTF8.GetBytes(updated), token).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(handle, mode);
                }

                await Task.Run(() => staged.Flush(flushToDisk: true), token).ConfigureAwait(false);
            }

            await Capture(name, async captured =>
            {
                if (await CheckOriginal(captured, original, token).ConfigureAwait(false) != mode)
                {
                    throw new InvalidOperationException("The file permissions changed since review. Open the document again.");
                }
                token.ThrowIfCancellationRequested();
                Rename(temporary, this, name);
                installed = true;
            }).ConfigureAwait(false);
        }
        finally
        {
            handle.Dispose();
            if (!installed)
            {
                Remove(temporary);
            }
        }

        Remove(name + ".moving");
        if (!OperatingSystem.IsWindows())
        {
            RandomAccess.FlushToDisk(handles[^1]);
        }
    }

    private async Task<UnixFileMode> CheckOriginal(string name, byte[] expected, CancellationToken token)
    {
        using var file = OpenFile(name);
        var bytes = await BoundedReader.ReadToEnd(file, expected.Length, token).ConfigureAwait(false);
        if (bytes is null || !expected.AsSpan().SequenceEqual(bytes))
        {
            throw new InvalidOperationException("The file changed since it was reviewed. Open the document again.");
        }

        return OperatingSystem.IsWindows() ? default : File.GetUnixFileMode(file.SafeFileHandle);
    }

    private SafeFileHandle CreateTemporary(out string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return MoveNative.CreateTemporary(handles[^1], out name);
        }

        name = $".{RandomNumberGenerator.GetHexString(32)}.tmp";
        return File.OpenHandle(Path.Join(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    private void Remove(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            File.Delete(Path.Join(directory, name));
        }
        else
        {
            MoveNative.Remove(handles[^1], name);
        }
    }
}
