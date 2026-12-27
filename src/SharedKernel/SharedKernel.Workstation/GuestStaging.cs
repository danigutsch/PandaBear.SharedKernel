using System.Runtime.Versioning;

namespace SharedKernel.Workstation;

/// <summary>Keeps a file for root in the private runtime directory of the account while a program reads it.</summary>
[SupportedOSPlatform("linux")]
internal static class GuestStaging
{
    /// <summary>Writes the content to a new file that only the account and root can read, and removes the file after its use.</summary>
    /// <param name="runtimeDirectory">The private runtime directory of the account.</param>
    /// <param name="content">The content.</param>
    /// <param name="use">Gets the absolute path of the file.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The directory is not for the account only.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static async Task Use(string? runtimeDirectory, ReadOnlyMemory<byte> content, Func<string, Task> use, CancellationToken cancellationToken)
    {
        var directory = Path.Join(StagingDirectory.Require(runtimeDirectory), $"workstation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory, HomeFileModes.OwnerOnlyDirectory);
        try
        {
            var file = Path.Join(directory, "content");
            FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = HomeFileModes.OwnerOnly };
            FileStream stream = new(file, options);
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
            }

            await use(file).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
