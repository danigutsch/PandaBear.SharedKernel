using SharedKernel.MalwareScanning;

namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>A scanner that records what it was asked to scan and answers as a test scripts.</summary>
internal sealed class ScriptedScanner(MalwareScanResult? result = null, Exception? failure = null) : IMalwareScanner
{
    /// <summary>Gets how many scans were requested.</summary>
    public int Calls { get; private set; }

    /// <summary>Gets the bytes of the stream of the last scan.</summary>
    public byte[]? ScannedBytes { get; private set; }

    /// <inheritdoc />
    public async ValueTask<MalwareScanResult> Scan(Stream content, long length, CancellationToken ct)
    {
        Calls++;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, ct);
        ScannedBytes = copy.ToArray();
        return failure is null ? result ?? MalwareScanResult.Passed : throw failure;
    }
}
