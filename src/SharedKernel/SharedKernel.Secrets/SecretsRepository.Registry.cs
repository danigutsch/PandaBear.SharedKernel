namespace SharedKernel.Secrets;

/// <content>The operations on the declared credentials of <c>.config/sharedkernel-secrets-registry.json</c>.</content>
public sealed partial class SecretsRepository
{
    /// <summary>
    /// Judges every credential that <c>.config/sharedkernel-secrets-registry.json</c> declares: whether its file stores the key and whether the
    /// recorded date is within the maximum age, and reports a stored key that no entry declares. It reads names and dates only, decrypts nothing,
    /// and starts no process.
    /// </summary>
    /// <param name="settings">The clock and how far ahead a credential that falls due already needs action.</param>
    /// <param name="output">Receives one line per credential and a summary.</param>
    /// <param name="error">Receives a file that cannot be read, a refusal, or a failure.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>0 when nothing needs action, 1 when something does, and 2 when the registry or a file cannot be read.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> RegistryStatus(RegistryStatusSettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await OperationGuard.Run(error, async () => await RegistryStatusOperation.Run(_root, settings, output, error, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }
}
