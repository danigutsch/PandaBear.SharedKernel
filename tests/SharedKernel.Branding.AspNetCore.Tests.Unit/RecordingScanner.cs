using SharedKernel.MalwareScanning;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>A scanner that records the bytes it was asked to scan and answers as a test scripts.</summary>
internal sealed class RecordingScanner(MalwareScanResult? result = null, Exception? failure = null) : IMalwareScanner
{
    /// <summary>Gets the bytes of the last scan, or <see langword="null" /> when nothing was scanned.</summary>
    public byte[]? Scanned { get; private set; }

    /// <inheritdoc />
    public async ValueTask<MalwareScanResult> Scan(Stream content, long length, CancellationToken ct)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, ct);
        Scanned = copy.ToArray();
        return failure is null ? result ?? MalwareScanResult.Passed : throw failure;
    }
}
