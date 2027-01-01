namespace SharedKernel.Workstation;

/// <summary>Writes a file of the home directory that only its owner can read, such as the receipt of a delivery.</summary>
internal static class OwnerOnlyWrite
{
    /// <summary>Creates or replaces the file.</summary>
    /// <param name="descent">The file.</param>
    /// <param name="access">What creates and checks private files, or <see langword="null"/> to use the permissions of Unix.</param>
    /// <param name="content">The content.</param>
    /// <param name="ct">Cancels the write.</param>
    public static async Task Write(HomeDescent descent, EngineFileAccess? access, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        if (access is not null)
        {
            PrivateWrite write = new(access, descent);
            await write.Apply(await write.Observe(ct).ConfigureAwait(false), content, ct).ConfigureAwait(false);
            return;
        }

        var installed = await HomeWrite.Observe(descent, ct).ConfigureAwait(false);
        await new HomeWrite(descent, installed, content, HomeFileAccess.OwnerOnly).Apply(ct).ConfigureAwait(false);
    }
}
