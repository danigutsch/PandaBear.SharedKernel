using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Decodes content that already passed its pin with an external program, in a private temporary directory. The program
/// writes to its standard output, which is copied to a file there up to a limit. It inherits no forge token and none of the variables from which xz and bzip2 read options.
/// </summary>
/// <param name="executables">Finds the programs.</param>
/// <param name="run">
/// Runs a program and copies its standard output and standard error to two streams, each up to a number of bytes, as
/// <see cref="BoundedProcessRunner.RunToStreams(ProcessStartInfo, Stream, long, Stream, long, CancellationToken)"/> does.
/// </param>
internal sealed class ExternalDecoder(
    IExecutableResolver executables, Func<ProcessStartInfo, Stream, long, Stream, long, CancellationToken, Task<int>> run)
{
    private const int MaxErrorBytes = 64 * 1024;

    private static readonly string[] OptionVariables = ["XZ_DEFAULTS", "XZ_OPT", "BZIP2", "BZIP"];

    /// <summary>Reports whether the program of <paramref name="compression"/> is found.</summary>
    public bool IsAvailable(ExternalCompression compression) => executables.Find(compression.Program) is not null;

    /// <summary>
    /// Decodes <paramref name="content"/> to at most <paramref name="maxBytes"/> and passes the open result to
    /// <paramref name="read"/>. The temporary directory is deleted afterwards, also on a failure.
    /// </summary>
    /// <exception cref="InvalidOperationException">The program is not found.</exception>
    /// <exception cref="InvalidDataException">The program cannot start, fails, runs too long, or writes more than the limit.</exception>
    /// <exception cref="IOException">A temporary file cannot be written or read.</exception>
    public async Task<T> Decode<T>(
        ExternalCompression compression,
        ReadOnlyMemory<byte> content,
        long maxBytes,
        Func<Stream, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        var program = executables.Find(compression.Program) ?? throw new InvalidOperationException(compression.MissingMessage);
        var directory = Directory.CreateTempSubdirectory("sharedkernel-externals-");
        try
        {
            var decoded = Path.Combine(directory.FullName, "content");
            var source = decoded + compression.Extension;
            await File.WriteAllBytesAsync(source, content, cancellationToken).ConfigureAwait(false);
            var stream = new FileStream(
                decoded,
                new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
            await using (stream.ConfigureAwait(false))
            {
                var start = PackageReaderSupport.CreateStartInfo(program, ["-dc", source]);
                start.WorkingDirectory = directory.FullName;
                ProcessEnvironment.RemoveForgeTokens(start);
                ProcessEnvironment.Remove(start, OptionVariables);
                await Run(compression.Program, start, stream, maxBytes, cancellationToken).ConfigureAwait(false);
                stream.Position = 0;
                return await read(stream, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private async Task Run(string program, ProcessStartInfo start, Stream output, long maxBytes, CancellationToken cancellationToken)
    {
        using var error = new MemoryStream();
        int exitCode;
        try
        {
            exitCode = await run(start, output, maxBytes, error, MaxErrorBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new InvalidDataException($"{program} did not decompress the asset: {exception.Message}", exception);
        }

        if (exitCode != 0)
        {
            throw new InvalidDataException(PackageReaderSupport.Failed(program, exitCode, Encoding.UTF8.GetString(error.ToArray())));
        }
    }
}
