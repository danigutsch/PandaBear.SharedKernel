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
    private readonly ReviewedFile selected;

    /// <summary>Keeps the selected path, original ciphertext, and provider used to open this document.</summary>
    internal AgeEditSession(string root, RepositoryPath path, ReviewedFile selected, byte[] original, SecretBytes content, IAgeTool age)
    {
        this.root = root;
        this.path = path;
        this.original = original;
        Content = content;
        this.age = age;
        this.selected = selected;
    }

    /// <summary>Opens the selected document and transfers the checked file and decrypted bytes to a new session.</summary>
    /// <exception cref="ArgumentNullException">The file or identity is null.</exception>
    internal static async Task<Result<AgeEditSession>> Open(string root, SecretsPrograms programs, string file, AgeIdentityRef identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(identity);
        cancellationToken.ThrowIfCancellationRequested();
        if (!BrowseOperation.IsAgePath(file))
        {
            return Result.Error<AgeEditSession>("Select a repository-relative .age file.");
        }

        ReviewedFile? selected = null;
        try
        {
            var path = RepositoryPath.Parse(file);
            selected = new ReviewedFile(root, path);
            var original = await selected.Read(SopsFileLimits.MaxBytes, cancellationToken).ConfigureAwait(false);
            var age = programs.Age();
            var decrypted = await age.Decrypt(identity, original, cancellationToken).ConfigureAwait(false);
            if (decrypted.IsFailure)
            {
                return Result.Error<AgeEditSession>("The selected identity could not decrypt the age file.");
            }

            var session = new AgeEditSession(root, path, selected, original, decrypted.Value, age);
            selected = null; // WHY: The session now owns the checked directory.
            return Result.Ok(session);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return Result.Error<AgeEditSession>("The age file or provider is unavailable.");
        }
        finally
        {
            selected?.Dispose();
        }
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

            await selected.Replace(original, encrypted.Value, cancellationToken).ConfigureAwait(false);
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
    public void Dispose()
    {
        Content.Dispose();
        selected.Dispose();
    }
}
