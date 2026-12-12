using SharedKernel.DocumentWorkflow;
using SharedKernel.Results;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Records calls and returns the immutable handle for the test release document.</summary>
internal sealed class ReleaseDocumentArtifactStore : IDocumentArtifactStore
{
    private int writes;

    /// <summary>Gets how many write requests the store handled.</summary>
    public int Writes => Volatile.Read(ref writes);

    /// <summary>Gets or sets work that another writer completes while the artifact is being stored.</summary>
    public Func<CancellationToken, Task>? DuringWrite { get; set; }

    /// <inheritdoc />
    public async ValueTask<Result<string>> Write(DocumentArtifactWrite artifact, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref writes);
        if (DuringWrite is not null)
        {
            await DuringWrite(ct);
        }

        return Result.Ok("private/release-1");
    }
}
