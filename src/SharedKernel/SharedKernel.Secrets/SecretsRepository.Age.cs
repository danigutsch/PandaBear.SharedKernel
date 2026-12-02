using SharedKernel.IO;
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
    public async Task<Result<AgeEditSession>> OpenAgeDocument(string file, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(identity);
        cancellationToken.ThrowIfCancellationRequested();
        if (!BrowseOperation.IsAgePath(file))
        {
            return Result.Error<AgeEditSession>("Select a repository-relative .age file.");
        }

        try
        {
            var path = RepositoryPath.Parse(file);
            var (original, problem) = await GuardedFileReader.Read(path.ResolveUnder(_root), SopsFileLimits.MaxBytes, _programs.FileReadTimeout, cancellationToken).ConfigureAwait(false);
            if (problem is not null)
            {
                return Result.Error<AgeEditSession>(problem);
            }

            var age = _programs.Age();
            var decrypted = await age.Decrypt(identity, original, cancellationToken).ConfigureAwait(false);
            return decrypted.IsSuccess
                ? Result.Ok(new AgeEditSession(_root, path, original, decrypted.Value, age, _programs.FileReadTimeout))
                : Result.Error<AgeEditSession>("The selected identity could not decrypt the age file.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return Result.Error<AgeEditSession>("The age file or provider is unavailable.");
        }
    }
}
