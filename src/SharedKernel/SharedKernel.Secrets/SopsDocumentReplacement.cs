using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Keeps generated content in an encrypted file of a repository.</summary>
public static class SopsDocumentReplacement
{
    /// <summary>
    /// Encrypts new content into a file for exactly the recipients of its creation rule, unless a receipt proves that the file already holds that
    /// content. An existing file is replaced only when it has exactly those recipients and nobody changed it meanwhile. No identity is needed.
    /// </summary>
    /// <param name="root">The absolute repository root.</param>
    /// <param name="programs">The programs, of which only sops is used.</param>
    /// <param name="settings">The file, the content, and where the receipt is.</param>
    /// <param name="cancellationToken">Cancels the operation and ends sops.</param>
    /// <returns>The outcome, or an error that never holds content.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="root"/> is not an absolute path.</exception>
    public static async Task<Result<ReplaceOutcome>> Replace(string root, SecretsPrograms programs, ReplaceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(settings);
        if (!Path.IsPathFullyQualified(root))
        {
            throw new ArgumentException("The root must be an absolute path.", nameof(root));
        }

        return await ReplaceOperation.Run(root, programs, settings, cancellationToken).ConfigureAwait(false);
    }
}
