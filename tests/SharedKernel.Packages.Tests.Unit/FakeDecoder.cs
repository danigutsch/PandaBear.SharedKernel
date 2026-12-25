using System.Diagnostics;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>
/// Behaves as <c>xz -dc file</c> and <c>bzip2 -dc file</c> under a bounded runner: it writes the content registered for
/// the compressed file to the standard output, up to the limit, and fails for other content or arguments.
/// </summary>
internal sealed class FakeDecoder
{
    private readonly Dictionary<string, byte[]> _decoded = new(StringComparer.Ordinal);
    private readonly List<DecoderRun> _runs = [];

    /// <summary>Gets the runs, in order.</summary>
    public IReadOnlyList<DecoderRun> Runs => _runs;

    /// <summary>Gets or sets what every run throws instead of decoding.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Makes the program return <paramref name="decoded"/> for the compressed content.</summary>
    public void Decodes(byte[] compressed, byte[] decoded) => _decoded[ExternalSamples.Sha256(compressed)] = decoded;

    /// <summary>Runs the program and returns its exit code.</summary>
    public async Task<int> Run(
        ProcessStartInfo startInfo, Stream output, long maxOutputBytes, Stream error, long maxErrorBytes, CancellationToken cancellationToken)
    {
        _runs.Add(new DecoderRun(startInfo, maxOutputBytes));
        if (Failure is not null)
        {
            throw Failure;
        }

        if (startInfo.ArgumentList is not ["-dc", var source]
            || !_decoded.TryGetValue(ExternalSamples.Sha256(await File.ReadAllBytesAsync(source, cancellationToken)), out var decoded))
        {
            await error.WriteAsync("unexpected end of input"u8.ToArray(), cancellationToken);
            return 1;
        }

        await output.WriteAsync(decoded.AsMemory(0, (int)Math.Min(decoded.Length, maxOutputBytes)), cancellationToken);
        return decoded.Length <= maxOutputBytes ? 0 : throw new InvalidOperationException("The process wrote more output than the limit allows.");
    }
}
