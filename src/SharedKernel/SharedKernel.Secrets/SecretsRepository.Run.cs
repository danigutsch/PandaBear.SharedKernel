namespace SharedKernel.Secrets;

/// <content>The operation that hands a value to a program.</content>
public sealed partial class SecretsRepository
{
    /// <summary>
    /// Decrypts one value, or reads it from <see cref="RunSettings.OpenValue"/>, and starts a program that receives it in its environment, with the
    /// terminal of the caller. An encrypted file must have exactly the recipients of its creation rule. The program gets no other variable of the host than the settings name.
    /// </summary>
    /// <param name="settings">The value, the program and its environment.</param>
    /// <param name="error">Receives a refusal or failure, which never holds the value.</param>
    /// <param name="cancellationToken">Cancels the operation. A started program is asked to end and killed after <see cref="SystemToolRunner.AttachedGracePeriod"/>.</param>
    /// <returns>The exit code of the program, or one of <see cref="RunExitCodes"/> when it was not started or was killed.</returns>
    /// <remarks>
    /// Another process of the same account can read the environment of the program. A process that the program detaches keeps the value after the
    /// program ended.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> Run(RunSettings settings, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return await OperationGuard.Run(error, async () => await RunOperation.Run(_root, _programs, settings, error, cancellationToken).ConfigureAwait(false), cancellationToken, RunExitCodes.NotStarted).ConfigureAwait(false);
    }
}
