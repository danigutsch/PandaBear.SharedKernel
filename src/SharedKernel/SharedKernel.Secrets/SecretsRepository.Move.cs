using SharedKernel.Results;

namespace SharedKernel.Secrets;

public sealed partial class SecretsRepository
{
    /// <summary>Moves ciphertext to a new repository-relative path with the same format and recipient policy.</summary>
    /// <param name="file">The selected encrypted file.</param>
    /// <param name="destination">The new file, in an existing directory.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>The new relative path on success, or a refusal.</returns>
    /// <exception cref="ArgumentNullException">A path argument is null.</exception>
    public async Task<Result<string>> MoveFile(string file, string destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(destination);
        return await MoveOperation.Run(_root, file, destination, cancellationToken).ConfigureAwait(false);
    }
}
