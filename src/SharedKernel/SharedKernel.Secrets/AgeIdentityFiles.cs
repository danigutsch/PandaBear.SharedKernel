namespace SharedKernel.Secrets;

/// <summary>
/// Checks and restores age identity files, the files that hold private keys outside every repository. Each operation writes
/// a refusal or failure to the error writer with control characters escaped, and never key material.
/// </summary>
public sealed class AgeIdentityFiles
{
    private readonly Func<IAgeTool> _age;

    /// <summary>Creates the operations over an age provider.</summary>
    /// <param name="age">Finds the provider. It is called only when an identity's recipient must be derived, and may throw <see cref="InvalidOperationException"/> when the program is missing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="age"/> is <see langword="null"/>.</exception>
    public AgeIdentityFiles(Func<IAgeTool> age)
    {
        ArgumentNullException.ThrowIfNull(age);
        _age = age;
    }

    /// <summary>
    /// The exit code of <see cref="Restore"/> when something already exists at the identity path. It is kept as it is.
    /// </summary>
    public const int AlreadyExists = 3;

    /// <summary>
    /// Checks that an age identity file exists as a regular file with one name, belongs to the current user, and gives nobody
    /// else a permission, in a directory with the same properties, and that no component of its path is a symbolic link. With
    /// <see cref="CheckIdentitySettings.Recipients"/> or <see cref="CheckIdentitySettings.RequireSingle"/> it also derives the
    /// recipients of the file's native identities with <see cref="IAgeTool.ReadRecipient"/>. It changes nothing and never reports
    /// key material.
    /// </summary>
    /// <param name="settings">The identity file and the recipients to look for.</param>
    /// <param name="output">Receives each finding, or that the file is private, and what it holds.</param>
    /// <param name="error">Receives a refusal or failure.</param>
    /// <param name="cancellationToken">Cancels the operation and ends the program.</param>
    /// <returns><c>0</c> when everything holds, <c>1</c> for a finding, also when there is no file, and <c>2</c> when the content cannot be judged.</returns>
    /// <remarks>Available on Linux and macOS; elsewhere the result is <c>2</c>, because the file has no Unix owner and mode.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> Check(CheckIdentitySettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        return await OperationGuard.Run(error, async () => OperatingSystem.IsWindows() ? throw IdentityLocation.Unsupported() : await IdentityCheckOperation.Run(_age, settings, output, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes one native age identity, such as a backup from a password manager, to a new file with mode 0600, in one step
    /// and without following a symbolic link. A missing directory is created with mode 0700; an existing one must already be
    /// private and is not changed. It never overwrites, and without <see cref="RestoreIdentitySettings.Force"/> it only
    /// previews and reads no identity.
    /// </summary>
    /// <param name="settings">The identity file to create and the source of its content.</param>
    /// <param name="output">Receives the preview or the public recipient.</param>
    /// <param name="error">Receives a refusal or failure, never key material.</param>
    /// <param name="cancellationToken">Cancels the operation and ends the program.</param>
    /// <returns>
    /// <c>0</c> when the file was written or previewed, <c>1</c> when the identity belongs to another recipient, <c>2</c> when
    /// the request or the input was refused, and <see cref="AlreadyExists"/> when the path is taken.
    /// </returns>
    /// <remarks>Available on Linux and macOS; elsewhere the result is <c>2</c>.</remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public async Task<int> Restore(RestoreIdentitySettings settings, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        return await OperationGuard.Run(error, async () => OperatingSystem.IsWindows() ? throw IdentityLocation.Unsupported() : await IdentityRestoreOperation.Run(_age, settings, output, error, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
    }
}
