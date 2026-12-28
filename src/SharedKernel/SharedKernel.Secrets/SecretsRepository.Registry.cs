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

    /// <summary>
    /// Stores a value under a key that <c>.config/sharedkernel-secrets-registry.json</c> declares, with sops, and records the UTC date of the change
    /// in that file. The data key, the recipients and every other value of the encrypted file stay as they are. A key that is not declared is refused
    /// before the value is read, and a value that the file already stores changes neither the file nor the date.
    /// </summary>
    /// <param name="settings">The key, its file when several declare it, the identity, the input of the value and the clock.</param>
    /// <param name="output">Receives one line that tells whether the value changed. It never holds the value.</param>
    /// <param name="error">Receives a refusal or failure, which never holds the value.</param>
    /// <param name="cancellationToken">Cancels the operation and ends sops.</param>
    /// <returns>0 when the value is stored or was already stored, and 2 when it was refused or failed.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> RegistrySet(RegistrySetSettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        return await OperationGuard.Run(error, async () => await RegistrySetOperation.Run(_root, _programs, settings, output, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }
}
