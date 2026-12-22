using System.Diagnostics;
using System.Text;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Reads the input files of the retired signer check and has OpenSSH validate the records.</summary>
internal static class RetiredSignerInputs
{
    /// <summary>The largest allowed signers file that is read.</summary>
    internal const int MaxSignerBytes = 1024 * 1024;
    private const string KeygenPath = "/usr/bin/ssh-keygen";
    private static readonly TimeSpan KeygenTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Reads a bounded, regular UTF-8 file without control characters.</summary>
    /// <exception cref="InvalidDataException">The file is empty, too large or has control characters.</exception>
    /// <exception cref="PlatformNotSupportedException">The system is not Linux.</exception>
    internal static async Task<string> Read(string path, int maxBytes, CancellationToken ct)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The check needs Linux.");
        }

        // WHY: Neither a symbolic link nor a pipe or device is read.
        using var handle = LinuxRegularFile.OpenRead(path);
        var stream = new FileStream(handle, FileAccess.Read);
        await using (stream.ConfigureAwait(false))
        {
            var bytes = await BoundedReader.ReadToEnd(stream, maxBytes, ct).ConfigureAwait(false);
            if (bytes is not { Length: > 0 })
            {
                throw new InvalidDataException("The input is empty or too large.");
            }

            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
            return text.Any(static character => char.IsControl(character) && character is not ('\n' or '\t'))
                ? throw new InvalidDataException("The input has control characters.")
                : text;
        }
    }

    /// <summary>Has OpenSSH reject records that are not valid allowed signers.</summary>
    /// <exception cref="InvalidDataException">OpenSSH rejects the records.</exception>
    internal static async Task Validate(string signers, CancellationToken ct)
    {
        var start = new ProcessStartInfo(KeygenPath);
        foreach (var argument in (string[])["-Y", "match-principals", "-I", "check", "-f", "/dev/stdin"])
        {
            start.ArgumentList.Add(argument);
        }

        var result = await new BoundedProcessRunner(KeygenTimeout)
            .Capture(start, Encoding.UTF8.GetBytes(signers), MaxSignerBytes, MaxSignerBytes, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidDataException("OpenSSH rejects the allowed signers.");
        }
    }
}
