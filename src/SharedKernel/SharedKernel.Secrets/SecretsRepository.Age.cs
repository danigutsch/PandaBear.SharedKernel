using SharedKernel.Results;

namespace SharedKernel.Secrets;

public sealed partial class SecretsRepository
{
    /// <summary>Decrypts one standalone armored or binary age file into memory with an explicitly selected identity.</summary>
    /// <param name="file">The repository-relative .age file.</param>
    /// <param name="identity">The identity file used to reveal its contents.</param>
    /// <param name="cancellationToken">Cancels the read and decryption.</param>
    /// <returns>A disposable session holding the plaintext and the encrypted version that was opened.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public async Task<Result<AgeEditSession>> OpenAgeDocument(string file, AgeIdentityRef identity, CancellationToken cancellationToken) =>
        await AgeEditSession.Open(_root, _programs, file, identity, cancellationToken).ConfigureAwait(false);
}
