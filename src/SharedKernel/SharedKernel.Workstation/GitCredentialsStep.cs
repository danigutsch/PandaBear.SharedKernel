using System.Text.Json;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Gives declared values of a decrypted document to Git as credentials, which the credential helper of the account keeps. It never decrypts
/// anything and never removes a credential. A value is only on the standard input and output of Git: never in an argument, a variable, a
/// message, or the receipt.
/// </summary>
public sealed class GitCredentialsStep : IConvergenceStep
{
    private readonly GitCredentialsDeclaration _declaration;
    private readonly PrivateDocument _document;
    private readonly string _home;
    private readonly string? _revision;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The credentials.</param>
    /// <param name="document">The decrypted document. The caller disposes it after the step.</param>
    /// <param name="home">The absolute home directory. On Linux no part of its path may be a symbolic link.</param>
    /// <param name="revision">
    /// What names this version of the document in the receipt, such as the digest of the encrypted file, or <see langword="null"/> to
    /// record nothing. It is not protected, so it must not depend on the decrypted text alone.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="declaration"/> or <paramref name="revision"/> is invalid, or <paramref name="home"/> is not absolute.
    /// </exception>
    public GitCredentialsStep(GitCredentialsDeclaration declaration, PrivateDocument document, string home, string? revision = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _home = Validate(declaration, home, revision);
        _declaration = declaration;
        _document = document;
        _revision = revision;
        Store = new GitCredentialStore(_home);
    }

    /// <inheritdoc />
    public string Name => "git-credentials";

    /// <summary>Gets what asks Git, which only a test changes.</summary>
    internal GitCredentialStore Store { get; init; }

    /// <summary>
    /// Gets the addresses whose credential helper an earlier step of an apply installs. A plan, in which that step changed nothing yet, then
    /// lists the credential instead of blocking.
    /// </summary>
    internal IReadOnlyList<string> ExpectedHelpers { get; init; } = [];

    /// <summary>Gets what creates and checks private files, or <see langword="null"/> to use the permissions of Unix.</summary>
    internal EngineFileAccess? Access { get; init; } = OperatingSystem.IsWindows() ? EngineFileAccess.Current() : null;

    /// <summary>
    /// Reports whether the last delivery was of this revision and this declaration, and Git still has a credential for each declared one. It
    /// needs no decrypted document, so a caller can skip the decryption. It cannot tell whether a kept password is still the delivered one.
    /// </summary>
    /// <param name="declaration">The credentials.</param>
    /// <param name="home">The absolute home directory.</param>
    /// <param name="revision">The revision of the document.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether a delivery of this revision is recorded and its credentials are there.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is invalid.</exception>
    /// <exception cref="IOException">The receipt cannot be read.</exception>
    /// <exception cref="InvalidOperationException">Another account can change a directory on the way, or Git cannot run.</exception>
    /// <exception cref="TimeoutException">Git does not answer in time.</exception>
    public static async Task<bool> IsDelivered(GitCredentialsDeclaration declaration, string home, string revision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(revision);
        var directory = Validate(declaration, home, revision);
        return await IsDelivered(declaration, directory, revision, new GitCredentialStore(directory), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks that the document has a usable password for every credential, before anything changes.</summary>
    /// <exception cref="InvalidOperationException">A value is missing, empty, no text, or has a control character. The message names the member only.</exception>
    internal void RequireValues()
    {
        foreach (var credential in _declaration.Credentials)
        {
            _ = Password(credential);
        }
    }

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        List<PlannedChange> changes = [];
        foreach (var credential in _declaration.Credentials)
        {
            if (!await Store.HasHelper(credential.Address, cancellationToken).ConfigureAwait(false))
            {
                if (ExpectedHelpers.Contains(credential.Address))
                {
                    changes.Add(StepGuard.Change(
                        $"store the credential of {credential.UserName} for {credential.Address} when home-files has installed the credential helper",
                        ChangePrivilege.Unprivileged,
                        static _ => throw new InvalidOperationException("A plan changes nothing.")));
                    continue;
                }

                return StepObservation.Blocked($"Git has no credential helper for {credential.Address}, so it would keep nothing. Give the account one first, such as with homeFiles.git.credentials.");
            }

            var password = Password(credential);
            var kept = await Store.Find(credential, cancellationToken).ConfigureAwait(false);
            if (kept != password)
            {
                changes.Add(StepGuard.Change(
                    $"{(kept is null ? "store" : "replace")} the credential of {credential.UserName} for {credential.Address}",
                    ChangePrivilege.Unprivileged,
                    async stop => await Keep(credential, password, stop).ConfigureAwait(false)));
            }
        }

        if (_revision is not null && (changes.Count != 0 || !await IsDelivered(_declaration, _home, _revision, Store, cancellationToken).ConfigureAwait(false)))
        {
            changes.Add(StepGuard.Change(
                $"record the delivery in {_declaration.Receipt}",
                ChangePrivilege.Unprivileged,
                async stop => await OwnerOnlyWrite.Write(Descent(_home, _declaration.Receipt), Access, GitCredentialsReceipt.Of(_declaration, _revision).ToBytes(), stop).ConfigureAwait(false)));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private static HomeDescent Descent(string home, string target) => new(home, RepositoryPath.Parse(target), AllowsGroupWrite: false);

    private static string Validate(GitCredentialsDeclaration declaration, string home, string? revision)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(DeclarationRules.RevisionProblem(revision), nameof(revision));
        return HomeDescent.Normalize(home);
    }

    private static async Task<bool> IsDelivered(GitCredentialsDeclaration declaration, string home, string revision, GitCredentialStore store, CancellationToken cancellationToken)
    {
        var receipt = await HomeWrite.Observe(Descent(home, declaration.Receipt), cancellationToken).ConfigureAwait(false);
        if (receipt is null || !receipt.Content.Span.SequenceEqual(GitCredentialsReceipt.Of(declaration, revision).ToBytes()))
        {
            return false;
        }

        foreach (var credential in declaration.Credentials)
        {
            if (await store.Find(credential, cancellationToken).ConfigureAwait(false) is null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the password of a credential. A line break would end it in what Git reads, and start another line there.</summary>
    private string Password(StoredCredential credential) =>
        _document.Value(credential.Member) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text && !text.Any(char.IsControl)
            ? text
            : throw new InvalidOperationException($"The member {credential.Member} of the decrypted document must be a text that is not empty and has no control character.");

    private async Task Keep(StoredCredential credential, string password, CancellationToken cancellationToken)
    {
        await Store.Keep(credential, password, cancellationToken).ConfigureAwait(false);
        if (await Store.Find(credential, cancellationToken).ConfigureAwait(false) != password)
        {
            throw new InvalidOperationException($"Git did not keep the credential for {credential.Address}: its credential helper stores nothing, or answers another password.");
        }
    }
}
