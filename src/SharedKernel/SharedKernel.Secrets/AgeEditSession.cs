using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>A decrypted standalone age document. Dispose it to clear its plaintext.</summary>
public sealed class AgeEditSession : IDisposable
{
    private readonly string root;
    private readonly RepositoryPath path;
    private readonly byte[] original;
    private readonly IAgeTool age;
    private readonly TimeSpan readTimeout;

    /// <summary>Keeps the selected path, original ciphertext, and provider used to open this document.</summary>
    internal AgeEditSession(string root, RepositoryPath path, byte[] original, SecretBytes content, IAgeTool age, TimeSpan readTimeout)
    {
        this.root = root;
        this.path = path;
        this.original = original;
        Content = content;
        this.age = age;
        this.readTimeout = readTimeout;
    }

    /// <summary>Gets the decrypted bytes, valid until the session is disposed or successfully saved.</summary>
    public SecretBytes Content { get; }

    /// <summary>Replaces the original ciphertext with armor encrypted for exactly the supplied recipients. Saving completes the session.</summary>
    /// <param name="content">The new plaintext. The caller retains ownership.</param>
    /// <param name="confirmedRecipients">The complete output recipient set explicitly selected by the caller. Original age recipients cannot be inferred.</param>
    /// <param name="cancellationToken">Cancels preparation before publication.</param>
    /// <returns>Success or a refusal, including a changed file or a path governed by a SOPS creation rule.</returns>
    /// <exception cref="ArgumentNullException">The recipient set is null.</exception>
    /// <exception cref="ObjectDisposedException">The session is disposed.</exception>
    public async Task<Result> Save(ReadOnlyMemory<byte> content, AgeRecipientSet confirmedRecipients, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmedRecipients);
        ObjectDisposedException.ThrowIf(Content.IsDisposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (content.Length > SopsFileLimits.MaxBytes)
        {
            return Result.Error("The edited document is too large.");
        }

        try
        {
            var encrypted = await age.Encrypt(confirmedRecipients, content, cancellationToken).ConfigureAwait(false);
            if (encrypted.IsFailure || Encoding.UTF8.GetByteCount(encrypted.Value) > SopsFileLimits.MaxBytes)
            {
                return Result.Error("The age provider could not produce a supported encrypted file.");
            }

            var policy = await SecretsConfigurationFile.ReadOptional(root, cancellationToken).ConfigureAwait(false);
            if (policy?.FirstMatchPath(path.ToString()) is not null)
            {
                return Result.Error("A SOPS creation rule covers the selected path. The age file was left unchanged.");
            }

            await EncryptedFileReplacement.Replace(path.ResolveUnder(root), original, encrypted.Value, readTimeout, cancellationToken).ConfigureAwait(false);
            Dispose();
            return Result.Ok();
        }
        catch (InvalidOperationException exception)
        {
            return Result.Error(exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
        {
            return Result.Error("The encrypted document could not be saved.");
        }
    }

    /// <inheritdoc />
    public void Dispose() => Content.Dispose();
}
