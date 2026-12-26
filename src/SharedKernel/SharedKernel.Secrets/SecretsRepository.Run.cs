namespace SharedKernel.Secrets;

/// <content>The operation that hands a value to a program.</content>
public sealed partial class SecretsRepository
{
    /// <summary>
    /// Decrypts one value and starts a program that receives it in its environment, with the terminal of the caller. The file must have exactly
    /// the recipients of its creation rule. The program gets no other variable of the host than the settings name.
    /// </summary>
    /// <param name="settings">The value, the program and its environment.</param>
    /// <param name="error">Receives a refusal or failure, which never holds the value.</param>
    /// <param name="cancellationToken">Cancels the operation and ends the program.</param>
    /// <returns>The exit code of the program, or <see cref="Processes.ToolExitCodes.NoResult"/> when it was not started.</returns>
    /// <remarks>Another process of the same account can read the environment of the program.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> Run(RunSettings settings, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return await Guard(error, async () => await RunOperation.Run(_root, _programs, settings, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }
}
